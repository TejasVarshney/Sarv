using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sarv.Core.Ai;

namespace Sarv.AI.Api;

/// <summary>A talk that this app keeps, and sends again with every question.</summary>
internal sealed class ApiConversation(Func<ApiAccessNow> access, HttpClient web, AiOptions options, TimeSpan patience) : IAiConversation
{
    /// <summary>Providers take 20 MB or more in one request. This leaves room for the next picture.</summary>
    private const int MostPictureText = 12_000_000;

    private readonly List<JsonObject> _talk = [];
    private Uri? _talkedTo;
    private int _pictureText;
    private bool _wasForgotten;

    public bool Remembers => !_wasForgotten;

    public async IAsyncEnumerable<string> SendAsync(AiTurn turn, [EnumeratorCancellation] CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = access();
        if (_talkedTo is not null && _talkedTo != now.Address)
        {
            // What was said to one provider is not told to another.
            Forget();
        }

        var question = Question(turn);
        var whole = new StringBuilder();
        string? ended = null;
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(ct);
        silence.CancelAfter(patience);
        HttpResponseMessage? answer = null;
        try
        {
            StreamReader lines;
            try
            {
                using var asking = now.Ask(HttpMethod.Post, "/chat/completions");
                
                // Whole, so that its length is known: not every server takes a request in pieces.
                asking.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(Request(question))) { Headers = { ContentType = new("application/json") } };
                answer = await web.SendAsync(asking, HttpCompletionOption.ResponseHeadersRead, silence.Token);
                if (!answer.IsSuccessStatusCode)
                {
                    if (answer.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge)
                    {
                        // Sending the same talk again would fail again.
                        Forget();
                    }

                    throw ApiFailure.Of(answer.StatusCode, await answer.Content.ReadAsStringAsync(silence.Token), now.Key);
                }

                lines = new(await answer.Content.ReadAsStreamAsync(silence.Token), Encoding.UTF8);
            }
            catch (Exception e) when (ApiFailure.Of(e, ct) is { } failure)
            {
                throw failure;
            }

            while (true)
            {
                string? text;
                try
                {
                    silence.CancelAfter(patience);
                    if (await lines.ReadLineAsync(silence.Token) is not { } line || line == "data: [DONE]")
                    {
                        break;
                    }

                    (text, var end) = Read(line, now.Key);
                    ended = end ?? ended;
                }
                catch (Exception e) when (ApiFailure.Of(e, ct) is { } failure)
                {
                    throw failure;
                }

                if (!string.IsNullOrEmpty(text))
                {
                    whole.Append(text);
                    yield return text;
                }
            }
        }
        finally
        {
            answer?.Dispose();
        }

        ct.ThrowIfCancellationRequested();
        switch (ended)
        {
            case "length":
                throw new AiException(AiFailure.Stopped, "The answer grew too long.");
            case "content_filter":
                throw new AiException(AiFailure.Refused, "The AI declined to answer.");
            case null:
                throw new AiException(AiFailure.Offline, "The connection broke in the middle of the answer.");
        }

        Keep(question, whole.ToString(), turn, now.Address);
    }

    public ValueTask DisposeAsync() => default;

    private static JsonObject Question(AiTurn turn)
    {
        var content = new JsonArray();
        if (turn.Image is { } image)
        {
            content.Add(new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/png;base64," + Convert.ToBase64String(image.Png) } });
        }

        content.Add(new JsonObject { ["type"] = "text", ["text"] = turn.Text });
        return new() { ["role"] = "user", ["content"] = content };
    }

    /// <summary>One line of the stream. Others than "data:" are comments that keep the connection open.</summary>
    private static (string? Text, string? Ended) Read(string line, string? key)
    {
        const string data = "data:";
        if (!line.StartsWith(data, StringComparison.Ordinal))
        {
            return default;
        }

        using var piece = JsonDocument.Parse(line.AsMemory(data.Length));
        if (piece.RootElement.TryGetProperty("error", out _))
        {
            throw ApiFailure.Of(HttpStatusCode.InternalServerError, piece.RootElement.GetRawText(), key);
        }

        if (!piece.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
        {
            return default;
        }

        var choice = choices[0];
        var text = choice.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object
            && delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String ? content.GetString() : null;
        var ended = choice.TryGetProperty("finish_reason", out var reason) && reason.ValueKind == JsonValueKind.String ? reason.GetString() : null;
        return (text, ended);
    }

    /// <summary>Only what every provider knows: limits and effort have other names at each.</summary>
    private JsonObject Request(JsonObject question) => new()
    {
        ["model"] = options.Model,
        ["stream"] = true,
        ["messages"] = new JsonArray(
        [
            new JsonObject { ["role"] = "system", ["content"] = options.Instructions },
            .. _talk.Append(question).Select(m => m.DeepClone()),
        ]),
    };

    private void Keep(JsonObject question, string answer, AiTurn turn, Uri address)
    {
        _talk.Add(question);
        _talk.Add(new() { ["role"] = "assistant", ["content"] = answer });
        (_talkedTo, _wasForgotten) = (address, false);
        _pictureText += (turn.Image?.Png.Length ?? 0) / 3 * 4;
        if (_pictureText > MostPictureText)
        {
            Forget();
        }
    }

    private void Forget()
    {
        _wasForgotten |= _talk.Count > 0;
        _talk.Clear();
        (_pictureText, _talkedTo) = (0, null);
    }
}
