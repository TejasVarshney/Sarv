using System.Text.Json.Nodes;
using Sarv.AI.Api;
using Sarv.Core.Ai;
using Sarv.Core.Settings;
using Sarv.Fakes;

namespace Sarv.AI.Tests;

public sealed class ApiTests : IAsyncDisposable
{
    private const string Key = "sk-made-up-for-tests";
    private static readonly AiTurn Question = new("Where is the nucleus?", new([1, 2, 3], 10, 20));
    private static readonly AiTurn Next = new("और रिक्तिका?", null);

    private readonly FakeApi _server = new();
    private readonly FakeSecretStore _secrets = new();
    private readonly FakeSettings _settings;
    private readonly ApiConnection _api;

    public ApiTests()
    {
        _settings = new(new() { Age = AgeBand.Adult, ApiAddress = _server.Address.ToString() });
        _secrets.Write(ApiAccess.SecretName(_server.Address), Key + "\r\n");
        _api = new(_secrets, _settings, new SocketsHttpHandler { AllowAutoRedirect = false }, TimeSpan.FromSeconds(5));
    }

    private static CancellationToken Now => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _api.Dispose();
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task The_answer_comes_in_pieces_and_everything_is_sent()
    {
        _server.Replies.Enqueue(FakeApi.Answer(["{\"say\":", "\"नमस्ते\"}", "\n"]));
        await using var talk = await Start();
        Assert.Equal(["{\"say\":", "\"नमस्ते\"}", "\n"], await All(talk.SendAsync(Question, Now)));
        var request = Assert.Single(_server.Requests);
        Assert.StartsWith("POST /v1/chat/completions", request.First, StringComparison.Ordinal);
        Assert.Equal("Bearer " + Key, request.Headers["Authorization"]);
        var expected = JsonNode.Parse("""
            {
              "model": "some-model",
              "stream": true,
              "messages": [
                { "role": "system", "content": "Teach." },
                {
                  "role": "user",
                  "content": [
                    { "type": "image_url", "image_url": { "url": "data:image/png;base64,AQID" } },
                    { "type": "text", "text": "Where is the nucleus?" }
                  ]
                }
              ]
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, request.Json), request.Body);
    }

    [Fact]
    public async Task The_next_question_sends_the_talk_so_far()
    {
        _server.Replies.Enqueue(FakeApi.Answer(["One", " two."]));
        _server.Replies.Enqueue(FakeApi.Answer(["Three."]));
        await using var talk = await Start();
        await All(talk.SendAsync(Question, Now));
        Assert.True(talk.Remembers);
        await All(talk.SendAsync(Next, Now));
        var messages = _server.Requests[1].Json["messages"]!.AsArray();
        Assert.Equal(["system", "user", "assistant", "user"], messages.Select(m => (string?)m!["role"]));
        Assert.Equal("One two.", (string?)messages[2]!["content"]);
    }

    [Fact]
    public async Task Another_address_hears_nothing_of_the_talk_and_gets_no_key_of_another()
    {
        _server.Replies.Enqueue(FakeApi.Answer(["One."]));
        await using var talk = await Start();
        await All(talk.SendAsync(Question, Now));
        await using var other = new FakeApi();
        other.Replies.Enqueue(FakeApi.Answer(["Two."]));
        _settings.Save(_settings.Current with { ApiAddress = other.Address.ToString() });
        await All(talk.SendAsync(Next, Now));
        var request = Assert.Single(other.Requests);
        Assert.Equal(2, request.Json["messages"]!.AsArray().Count);
        Assert.False(request.Headers.ContainsKey("Authorization"));
        Assert.DoesNotContain(Key, request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelling_closes_the_connection_and_the_next_question_works()
    {
        _server.Replies.Enqueue(FakeApi.Answer(["One"], staysOpen: true));
        _server.Replies.Enqueue(FakeApi.Answer(["Two"]));
        await using var talk = await Start();
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in talk.SendAsync(Question, stop.Token))
            {
                await stop.CancelAsync();
            }
        });
        await _server.WasLeft.Task.WaitAsync(TimeSpan.FromSeconds(5), Now);
        Assert.Equal(["Two"], await All(talk.SendAsync(Next, Now)));
        Assert.Equal(2, _server.Requests[1].Json["messages"]!.AsArray().Count);
    }

    [Theory]
    [InlineData(401, """{"error":{"message":"Bad key sk-made-up-for-tests."}}""", AiFailure.SignedOut, "Bad key (key).")]
    [InlineData(400, """[{"error":{"code":400,"message":"Please pass a valid API key"}}]""", AiFailure.SignedOut, "Please pass a valid API key")]
    [InlineData(400, """{"code":"invalid-argument","error":"Incorrect API key provided."}""", AiFailure.SignedOut, "Incorrect API key provided.")]
    [InlineData(401, """{"detail":"Invalid API Key"}""", AiFailure.SignedOut, "Invalid API Key")]
    [InlineData(402, "", AiFailure.UsageLimit, "The API answered with an error 402.")]
    [InlineData(429, """{"error":{"message":"Slow down."}}""", AiFailure.UsageLimit, "Slow down.")]
    [InlineData(400, """{"error":{"message":"Your credit balance is too low."}}""", AiFailure.UsageLimit, "Your credit balance is too low.")]
    [InlineData(404, """{"error":{"message":"No such model."}}""", AiFailure.Unknown, "No such model.")]
    [InlineData(302, "", AiFailure.Unknown, "The API answered with an error 302.")]
    public async Task Failures_are_named_with_the_providers_words(int status, string body, AiFailure failure, string words)
    {
        _server.Replies.Enqueue(FakeApi.Error(status, body));
        await using var talk = await Start();
        var e = await Assert.ThrowsAsync<AiException>(() => All(talk.SendAsync(Question, Now)));
        Assert.Equal((failure, words), (e.Failure, e.Message));
    }

    [Theory]
    [InlineData("length", AiFailure.Stopped)]
    [InlineData("content_filter", AiFailure.Refused)]
    [InlineData(null, AiFailure.Offline)]
    public async Task An_answer_that_is_not_whole_says_so_after_its_text(string? ended, AiFailure failure)
    {
        _server.Replies.Enqueue(FakeApi.Answer(["Half"], ended));
        await using var talk = await Start();
        var got = new List<string>();
        var e = await Assert.ThrowsAsync<AiException>(async () =>
        {
            await foreach (var piece in talk.SendAsync(Question, Now))
            {
                got.Add(piece);
            }
        });
        Assert.Equal(failure, e.Failure);
        Assert.Equal(["Half"], got);
    }

    [Fact]
    public async Task The_models_of_the_server_can_be_chosen_from()
    {
        _server.Replies.Enqueue(new(200, """{"data":[{"id":"models/b"},{"id":"a"}]}""", IsStream: false));
        Assert.Equal(["a", "b"], await _api.ModelsAsync(Now));
        Assert.StartsWith("GET /v1/models", _server.Requests[0].First, StringComparison.Ordinal);
        _server.Replies.Enqueue(FakeApi.Error(404, ""));
        Assert.True((await _api.CheckAsync(Now)).Ready);
        _server.Replies.Enqueue(new(200, "<html>Sign in to this Wi-Fi</html>", IsStream: false));
        Assert.False((await _api.CheckAsync(Now)).Ready);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_asked()
    {
        _settings.Save(_settings.Current with { ApiAddress = "https://api.example.com/v1" });
        Assert.Equal(AiFailure.SignedOut, (await _api.CheckAsync(Now)).Problem);
        Assert.Equal(AiFailure.SignedOut, (await Assert.ThrowsAsync<AiException>(Start)).Failure);
        Assert.Empty(_server.Requests);
    }

    [Theory]
    [InlineData("https://api.example.com/v1/", "https://api.example.com/v1")]
    [InlineData(" api.example.com/v1/chat/completions ", "https://api.example.com/v1")]
    [InlineData("http://localhost:11434/v1", "http://localhost:11434/v1")]
    [InlineData("http://api.example.com/v1", null)]
    [InlineData("https://me:secret@api.example.com/v1", null)]
    [InlineData("ftp://api.example.com", null)]
    [InlineData("", null)]
    public void An_address_is_encrypted_or_on_this_PC(string typed, string? address) =>
        Assert.Equal(address, ApiAccess.Address(typed)?.ToString().TrimEnd('/'));

    private Task<IAiConversation> Start() => _api.StartAsync(new("Teach.", "some-model"), Now);

    private static async Task<List<string>> All(IAsyncEnumerable<string> pieces)
    {
        var all = new List<string>();
        await foreach (var piece in pieces)
        {
            all.Add(piece);
        }

        return all;
    }
}
