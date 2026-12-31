using System.Text.Json;
using Sarv.Core.Ai;

namespace Sarv.AI.Codex;

/// <summary>The few things a line of Codex's output can mean to us.</summary>
internal abstract record CodexMessage
{
    private const int SignedOutStatus = 401;

    public static CodexMessage Read(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var message = document.RootElement;
            var hasId = message.TryGetProperty("id", out var id);
            if (Field(message, "method") is not { } method)
            {
                return hasId && id.TryGetInt32(out var number) ? ReadReply(message, number) : new Other();
            }

            if (hasId)
            {
                return new Request(id.GetRawText(), method);
            }

            var details = message.GetProperty("params");
            return method switch
            {
                "item/agentMessage/delta" when Field(details, "delta") is { Length: > 0 } text => new TextPiece(Field(details, "itemId") ?? "", text),
                "error" when details.GetProperty("willRetry").GetBoolean() => ReadRetry(details.GetProperty("error")),
                "turn/completed" => ReadEnd(details.GetProperty("turn")),
                _ => new Other(),
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            // Not a message, or one of a shape added later.
            return new Other();
        }
    }

    private static Reply ReadReply(JsonElement message, int id) =>
        message.TryGetProperty("result", out var result)
            ? new(id, result.Clone(), null)
            : new(id, default, message.TryGetProperty("error", out var error) ? Field(error, "message") ?? "" : "");

    private static Retrying ReadRetry(JsonElement error)
    {
        var words = Field(error, "additionalDetails") ?? Field(error, "message") ?? "";
        return new(NameByWords(words) ?? (Status(error) switch
        {
            null => AiFailure.Offline,
            SignedOutStatus => AiFailure.SignedOut,
            _ => AiFailure.Unknown,
        }), words);
    }

    private static Finished ReadEnd(JsonElement turn)
    {
        switch (Field(turn, "status"))
        {
            case "completed":
                return new(null, "");
            case "interrupted":
                return new(AiFailure.Stopped, "Codex stopped the answer.");
        }

        if (!turn.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
        {
            return new(AiFailure.Unknown, "");
        }

        var words = Field(error, "message") ?? "";
        var name = Field(error, "codexErrorInfo");
        return new(NameByCode(name) ?? NameByWords(words) ?? NameByConnection(error), words) { IsFull = name == "contextWindowExceeded" };
    }

    private static AiFailure? NameByCode(string? code) => code switch
    {
        "unauthorized" => AiFailure.SignedOut,
        "rateLimitExceeded" or "sessionBudgetExceeded" => AiFailure.UsageLimit,
        not null when code.EndsWith("LimitExceeded", StringComparison.Ordinal) => AiFailure.UsageLimit,
        "cyberPolicy" or "bioPolicy" or "misalignmentPolicyViolation" => AiFailure.Refused,
        _ => null,
    };

    /// <summary>For these two, Codex has no code of its own.</summary>
    private static AiFailure? NameByWords(string words) =>
        words.Contains("max_output_tokens", StringComparison.Ordinal) ? AiFailure.Stopped
        : words.Contains("content_filter", StringComparison.Ordinal) ? AiFailure.Refused
        : null;

    private static AiFailure NameByConnection(JsonElement error) =>
        !IsAboutConnection(error, out var status) ? AiFailure.Unknown
        : status is null ? AiFailure.Offline
        : status == SignedOutStatus ? AiFailure.SignedOut
        : AiFailure.Unknown;

    private static int? Status(JsonElement error) => IsAboutConnection(error, out var status) ? status : null;

    /// <param name="status">What the provider's server answered with, or null when nothing came back.</param>
    private static bool IsAboutConnection(JsonElement error, out int? status)
    {
        status = null;
        if (!error.TryGetProperty("codexErrorInfo", out var info) || info.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var kind in info.EnumerateObject())
        {
            if (kind.Value.ValueKind == JsonValueKind.Object && kind.Value.TryGetProperty("httpStatusCode", out var code))
            {
                status = code.ValueKind == JsonValueKind.Number ? code.GetInt32() : null;
                return true;
            }
        }

        return false;
    }

    private static string? Field(JsonElement o, string key) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <param name="Item">The message it belongs to. One answer can have more than one.</param>
    public sealed record TextPiece(string Item, string Text) : CodexMessage;

    /// <summary>Codex wants something from us, such as leave to run a command.</summary>
    /// <param name="Id">As it was written, since it can be a number or a text.</param>
    public sealed record Request(string Id, string Method) : CodexMessage;

    /// <param name="Error">Null when it worked.</param>
    public sealed record Reply(int Id, JsonElement Result, string? Error) : CodexMessage;

    /// <summary>The connection failed, and Codex asks again by itself, from the beginning.</summary>
    public sealed record Retrying(AiFailure Because, string Said) : CodexMessage;

    /// <param name="Failure">Null when the answer is complete.</param>
    public sealed record Finished(AiFailure? Failure, string Said) : CodexMessage
    {
        /// <summary>The talk has grown too long to go on.</summary>
        public bool IsFull { get; init; }
    }

    public sealed record Other : CodexMessage;
}
