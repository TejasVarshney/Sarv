using System.Text.Json.Nodes;
using Sarv.AI.AnthropicApi;
using Sarv.Core.Ai;
using Sarv.Fakes;

namespace Sarv.AI.Tests;

[Collection("Windows' settings")]
public sealed class AnthropicTests : IAsyncLifetime
{
    private const string Key = "sk-ant-made-up-for-tests";
    private static readonly AiTurn Question = new("Where is the nucleus?", new([1, 2, 3], 10, 20));
    private static readonly AiTurn Next = new("और रिक्तिका?", null);

    private readonly FakeAnthropic _server = new();
    private readonly FakeSecretStore _secrets = new();

    private static CancellationToken Now => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _secrets.Write("anthropic-api-key", Key);
        return default;
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task The_answer_comes_in_pieces()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["{\"say\":", "\"नमस्ते\"}", "\n"], thinking: "sig"));
        await using var c = await Start();
        Assert.Equal(["{\"say\":", "\"नमस्ते\"}", "\n"], await All(c.SendAsync(Question, Now)));
    }

    [Fact]
    public async Task Instructions_picture_and_question_are_sent()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["Hi."]));
        await using var c = await Start();
        await All(c.SendAsync(Question, Now));
        var request = Assert.Single(_server.Requests);
        Assert.StartsWith("POST /v1/messages", request.First);
        AssertJson("""
            {
              "model": "claude-sonnet-5-6",
              "max_tokens": 16000,
              "stream": true,
              "cache_control": { "type": "ephemeral" },
              "output_config": { "effort": "low" },
              "system": [ { "type": "text", "text": "Teach.", "cache_control": { "type": "ephemeral" } } ],
              "messages": [
                {
                  "role": "user",
                  "content": [
                    { "type": "image", "source": { "type": "base64", "media_type": "image/png", "data": "AQID" } },
                    { "type": "text", "text": "Where is the nucleus?" }
                  ]
                }
              ]
            }
            """, request.Json);
    }

    /// <summary>The provider refuses a talk whose earlier part was changed in any way.</summary>
    [Fact]
    public async Task The_second_question_sends_the_first_exchange_unchanged()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One", " two."], thinking: "signed+by/them=="));
        _server.Replies.Enqueue(FakeAnthropic.Answer(["Three."]));
        await using var c = await Start();
        await All(c.SendAsync(Question, Now));
        await All(c.SendAsync(Next, Now));

        var (first, second) = (_server.Requests[0].Json, _server.Requests[1].Json);
        var messages = second["messages"]!.AsArray();
        Assert.Equal(3, messages.Count);
        AssertJson(first["messages"]![0]!.ToJsonString(), messages[0]!);
        AssertJson(first["system"]!.ToJsonString(), second["system"]!);
        Assert.Equal("assistant", (string?)messages[1]!["role"]);
        var said = messages[1]!["content"]!.AsArray();
        Assert.Equal(("thinking", "", "signed+by/them=="), ((string?)said[0]!["type"], (string?)said[0]!["thinking"], (string?)said[0]!["signature"]));
        Assert.Equal(("text", "One two."), ((string?)said[1]!["type"], (string?)said[1]!["text"]));
        Assert.Equal("और रिक्तिका?", (string?)messages[2]!["content"]![0]!["text"]);
        Assert.True(c.Remembers);
    }

    [Fact]
    public async Task Cancelling_closes_the_connection()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"], staysOpen: true));
        _server.Replies.Enqueue(FakeAnthropic.Answer(["Two"]));
        await using var c = await Start();
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in c.SendAsync(Question, stop.Token))
            {
                stop.Cancel();
            }
        });
        await _server.WasLeft.Task.WaitAsync(TimeSpan.FromSeconds(5), Now);
        Assert.Equal(["Two"], await All(c.SendAsync(Next, Now)));
        Assert.Single(_server.Requests[1].Json["messages"]!.AsArray());
    }

    [Fact]
    public async Task Leaving_the_answer_early_closes_the_connection_too()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"], staysOpen: true));
        await using var c = await Start();
        await foreach (var _ in c.SendAsync(Question, Now))
        {
            break;
        }

        await _server.WasLeft.Task.WaitAsync(TimeSpan.FromSeconds(5), Now);
    }

    [Theory]
    [InlineData(401, "authentication_error", 1, AiFailure.SignedOut)]
    [InlineData(403, "permission_error", 1, AiFailure.SignedOut)]
    [InlineData(402, "billing_error", 1, AiFailure.UsageLimit)]
    [InlineData(429, "rate_limit_error", 3, AiFailure.UsageLimit)]
    [InlineData(529, "overloaded_error", 3, AiFailure.Unknown)]
    [InlineData(500, "api_error", 3, AiFailure.Unknown)]
    [InlineData(404, "not_found_error", 1, AiFailure.Unknown)]
    public async Task Failures_are_named_with_the_providers_words(int status, string type, int tries, AiFailure failure)
    {
        for (var i = 0; i < tries; i++)
        {
            _server.Replies.Enqueue(FakeAnthropic.Error(status, type, "Their own words."));
        }

        await using var c = await Start();
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal((failure, "Their own words.", tries), (e.Failure, e.Message, _server.Requests.Count));
    }

    /// <summary>This is how an account without any credit answers.</summary>
    [Fact]
    public async Task No_credit_is_a_usage_limit()
    {
        _server.Replies.Enqueue(FakeAnthropic.Error(400, "invalid_request_error", "Your credit balance is too low to access the Anthropic API."));
        await using var c = await Start();
        Assert.Equal(AiFailure.UsageLimit, (await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)))).Failure);
    }

    [Theory]
    [InlineData("refusal", AiFailure.Refused)]
    [InlineData("max_tokens", AiFailure.Stopped)]
    [InlineData("model_context_window_exceeded", AiFailure.Stopped)]
    public async Task An_answer_that_ends_badly_is_reported(string stopReason, AiFailure failure)
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"], stopReason));
        await using var c = await Start();
        var heard = new List<string>();
        var e = await Assert.ThrowsAsync<AiException>(() => Hear(c.SendAsync(Question, Now), heard));
        Assert.Equal(failure, e.Failure);
        Assert.Equal(["One"], heard);
    }

    [Theory]
    [InlineData("overloaded_error", AiFailure.Unknown)]
    [InlineData("rate_limit_error", AiFailure.UsageLimit)]
    public async Task An_error_in_the_middle_is_reported(string type, AiFailure failure)
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"], after: [$$$"""{"type":"error","error":{"type":"{{{type}}}","message":"Busy now."}}"""]));
        await using var c = await Start();
        var heard = new List<string>();
        var e = await Assert.ThrowsAsync<AiException>(() => Hear(c.SendAsync(Question, Now), heard));
        Assert.Equal((failure, "Busy now."), (e.Failure, e.Message));
        Assert.Equal(["One"], heard);
    }

    [Fact]
    public async Task A_connection_that_breaks_in_the_middle_is_reported()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"], after: []));
        await using var c = await Start();
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.Offline, e.Failure);
    }

    [Fact]
    public async Task A_page_that_answers_in_place_of_the_provider_is_no_connection()
    {
        const string Page = "<html>Sign in to the hotel's Wi-Fi</html>";
        _server.Replies.Enqueue(new(200, Page, IsStream: true));
        _server.Replies.Enqueue(new(200, Page, IsStream: false));
        await using var c = await Start();
        Assert.Equal(AiFailure.Offline, (await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)))).Failure);
        Assert.Equal((false, AiFailure.Offline), (await Connection().CheckAsync(Now)) is var s ? (s.Ready, s.Problem) : default);
    }

    [Fact]
    public async Task No_network_is_offline()
    {
        var connection = Unreachable();
        await using var c = await connection.StartAsync(new("Teach.", "claude-sonnet-5-6"), Now);
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.Offline, e.Failure);
        Assert.Equal(AiFailure.Offline, (await connection.CheckAsync(Now)).Problem);
    }

    [Fact]
    public async Task A_server_that_never_answers_is_given_up()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"], staysOpen: true));
        var connection = new AnthropicConnection(_secrets, _server.Address, patience: TimeSpan.FromMilliseconds(200));
        await using var c = await connection.StartAsync(new("Teach.", "claude-sonnet-5-6"), Now);
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.Offline, e.Failure);
    }

    [Fact]
    public async Task A_question_that_failed_is_not_kept()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"], "max_tokens"));
        _server.Replies.Enqueue(FakeAnthropic.Error(400, "invalid_request_error", "No."));
        _server.Replies.Enqueue(FakeAnthropic.Answer(["Three"]));
        await using var c = await Start();
        await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        await All(c.SendAsync(Next, Now));
        Assert.Equal("और रिक्तिका?", (string?)Assert.Single(_server.Requests[2].Json["messages"]!.AsArray())!["content"]![0]!["text"]);
    }

    /// <summary>Otherwise one refused request would make every later one fail too.</summary>
    [Fact]
    public async Task A_talk_the_provider_does_not_accept_is_forgotten()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"]));
        _server.Replies.Enqueue(FakeAnthropic.Error(400, "invalid_request_error", "The block is bound to a different conversation."));
        _server.Replies.Enqueue(FakeAnthropic.Answer(["Three"]));
        await using var c = await Start();
        await All(c.SendAsync(Question, Now));
        await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Next, Now)));
        Assert.False(c.Remembers);
        await All(c.SendAsync(Next, Now));
        Assert.Single(_server.Requests[2].Json["messages"]!.AsArray());
        Assert.True(c.Remembers);
    }

    /// <summary>One request may be 32 MB at most, and every picture is sent again each time.</summary>
    [Fact]
    public async Task A_talk_with_too_many_large_pictures_is_forgotten_in_time()
    {
        for (var i = 0; i < 4; i++)
        {
            _server.Replies.Enqueue(FakeAnthropic.Answer(["Yes."]));
        }

        await using var c = await Start();
        var large = Question with { Image = new(new byte[6_000_000], 10, 20) };
        await All(c.SendAsync(large, Now));
        Assert.True(c.Remembers);
        await All(c.SendAsync(large, Now));
        Assert.True(c.Remembers);
        await All(c.SendAsync(large, Now));
        Assert.False(c.Remembers);
        await All(c.SendAsync(large, Now));
        Assert.Single(_server.Requests[3].Json["messages"]!.AsArray());
        Assert.All(_server.Requests, r => Assert.InRange(r.Body.Length, 0, 32_000_000));
    }

    [Theory]
    [InlineData("  sk-ant-made-up-for-tests \r\n")]
    [InlineData("\uFEFFsk-ant-made-up-for-tests")]
    public async Task What_was_pasted_along_with_the_key_does_no_harm(string pasted)
    {
        _secrets.Write("anthropic-api-key", pasted);
        _server.Replies.Enqueue(FakeAnthropic.Answer(["Hi."]));
        await using var c = await Start();
        await All(c.SendAsync(Question, Now));
        Assert.Contains(_server.Requests[0].Headers, h => h.Value == Key || h.Value == $"Bearer {Key}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("sk-ant\r\nmade-up")]
    [InlineData("कुंजी")]
    public async Task Without_a_usable_key_the_student_is_signed_out(string? key)
    {
        _secrets.Delete("anthropic-api-key");
        if (key is not null)
        {
            _secrets.Write("anthropic-api-key", key);
        }

        var connection = Connection();
        Assert.Equal((false, AiFailure.SignedOut), ((await connection.CheckAsync(Now)) is var s ? (s.Ready, s.Problem) : default));
        Assert.Equal(AiFailure.SignedOut, (await Assert.ThrowsAsync<AiException>(() => connection.StartAsync(new("Teach.", "m"), Now))).Failure);
        Assert.Empty(_server.Requests);
    }

    /// <summary>What the AI thought belongs to the account it was thought in.</summary>
    [Fact]
    public async Task A_new_key_is_used_at_once_and_starts_a_new_talk()
    {
        _server.Replies.Enqueue(FakeAnthropic.Answer(["One"]));
        _server.Replies.Enqueue(FakeAnthropic.Answer(["Two"]));
        await using var c = await Start();
        await All(c.SendAsync(Question, Now));
        _secrets.Write("anthropic-api-key", "sk-ant-another");
        Assert.False(c.Remembers);
        await All(c.SendAsync(Next, Now));
        Assert.Contains(_server.Requests[1].Headers, h => h.Value.EndsWith("sk-ant-another", StringComparison.Ordinal));
        Assert.Single(_server.Requests[1].Json["messages"]!.AsArray());
    }

    [Fact]
    public async Task The_key_is_in_no_exception_or_log()
    {
        _server.Replies.Enqueue(FakeAnthropic.Error(401, "authentication_error", $"invalid key {Key}"));
        _server.Replies.Enqueue(FakeAnthropic.Error(401, "authentication_error", "invalid x-api-key"));
        await using var c = await Start();
        Assert.DoesNotContain(Key, (await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)))).ToString());
        Assert.DoesNotContain(Key, (await Connection().CheckAsync(Now)).ToString());

        var offline = Unreachable();
        await using var o = await offline.StartAsync(new("Teach.", "m"), Now);
        Assert.DoesNotContain(Key, (await Assert.ThrowsAsync<AiException>(() => All(o.SendAsync(Question, Now)))).ToString());
        Assert.DoesNotContain(Key, $"{c} {o} {offline}");
    }

    [Fact]
    public async Task A_key_in_the_environment_is_not_used()
    {
        string[] names = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_BASE_URL", "ANTHROPIC_PROFILE"];
        Array.ForEach(names, n => Environment.SetEnvironmentVariable(n, "http://stray.invalid"));
        try
        {
            _server.Replies.Enqueue(FakeAnthropic.Answer(["Hi."]));
            await using var c = await Start();
            await All(c.SendAsync(Question, Now));
            Assert.DoesNotContain(_server.Requests[0].Headers, h => h.Value.Contains("stray", StringComparison.Ordinal));

            _secrets.Delete("anthropic-api-key");
            Assert.Equal(AiFailure.SignedOut, (await Connection().CheckAsync(Now)).Problem);
            Assert.Single(_server.Requests);
        }
        finally
        {
            Array.ForEach(names, n => Environment.SetEnvironmentVariable(n, null));
        }
    }

    [Fact]
    public void The_real_address_does_not_come_from_the_environment()
    {
        Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", "http://stray.invalid");
        try
        {
            Assert.Equal(new Uri("https://api.anthropic.com"), new AnthropicConnection(_secrets).Address);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", null);
        }
    }

    /// <summary>The list of models costs nothing.</summary>
    [Fact]
    public async Task A_check_asks_for_the_list_of_models()
    {
        _server.Replies.Enqueue(new(200, """{"data":[],"has_more":false,"first_id":null,"last_id":null}""", IsStream: false));
        _server.Replies.Enqueue(FakeAnthropic.Error(401, "authentication_error", "invalid x-api-key"));
        Assert.True((await Connection().CheckAsync(Now)).Ready);
        Assert.StartsWith("GET /v1/models", _server.Requests[0].First);
        var status = await Connection().CheckAsync(Now);
        Assert.Equal((false, AiFailure.SignedOut), (status.Ready, status.Problem));
    }

    /// <summary>Nothing listens there. Windows needs two seconds to notice, so it is tried only once.</summary>
    private AnthropicConnection Unreachable() => new(_secrets, new("http://127.0.0.1:9"), patience: null, retries: 0);

    private AnthropicConnection Connection() => new(_secrets, _server.Address);

    private Task<IAiConversation> Start() => Connection().StartAsync(new("Teach.", "claude-sonnet-5-6"), Now);

    private static void AssertJson(string expected, JsonNode actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Expected {expected}\nbut it was {actual.ToJsonString()}");

    private static async Task Hear(IAsyncEnumerable<string> pieces, List<string> heard)
    {
        await foreach (var piece in pieces)
        {
            heard.Add(piece);
        }
    }

    private static async Task<List<string>> All(IAsyncEnumerable<string> pieces)
    {
        var all = new List<string>();
        await Hear(pieces, all);
        return all;
    }
}
