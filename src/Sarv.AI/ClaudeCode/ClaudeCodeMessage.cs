using System.Text.Json;
using Sarv.Core.Ai;

namespace Sarv.AI.ClaudeCode;

/// <summary>The few things a line of Claude Code's output can mean to us.</summary>
internal abstract record ClaudeCodeMessage
{
    /// <summary>Claude Code retries by itself, silently. This many tries without any reply means there is no connection.</summary>
    private const int TriesBeforeOffline = 3;

    public static ClaudeCodeMessage Read(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var message = document.RootElement;
            return Field(message, "type") switch
            {
                "stream_event" => ReadEvent(message),
                "assistant" when Field(message, "error") is { } error => new Failed(Name(error)),
                "system" when Field(message, "subtype") == "api_retry" => ReadRetry(message),
                "control_response" => new InterruptTaken(),
                "result" => ReadResult(message),
                _ => new Other(),
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // Not a message, or one of a shape added later.
            return new Other();
        }
    }

    private static ClaudeCodeMessage ReadEvent(JsonElement message) =>
        message.TryGetProperty("event", out var e) && e.TryGetProperty("delta", out var delta) && Field(delta, "type") == "text_delta"
        && Field(delta, "text") is { Length: > 0 } text
            ? new TextPiece(text)
            : new Other();

    private static ClaudeCodeMessage ReadRetry(JsonElement message)
    {
        var noReply = !message.TryGetProperty("error_status", out var status) || status.ValueKind == JsonValueKind.Null;
        return noReply && message.TryGetProperty("attempt", out var attempt) && attempt.GetInt32() >= TriesBeforeOffline
            ? new NoConnection()
            : new Other();
    }

    private static Finished ReadResult(JsonElement message)
    {
        var said = Field(message, "result") ?? "";
        var isError = message.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True;
        return Field(message, "stop_reason") switch
        {
            "refusal" => new(AiFailure.Refused, said),
            "max_tokens" => new(AiFailure.Stopped, said),
            _ => new(isError ? AiFailure.Unknown : null, said),
        };
    }

    private static AiFailure Name(string error) => error switch
    {
        "authentication_failed" or "oauth_org_not_allowed" => AiFailure.SignedOut,
        "rate_limit" or "billing_error" => AiFailure.UsageLimit,
        "max_output_tokens" => AiFailure.Stopped,
        _ => AiFailure.Unknown,
    };

    private static string? Field(JsonElement o, string key) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public sealed record TextPiece(string Text) : ClaudeCodeMessage;

    /// <summary>The reason for a failure. The turn still ends with <see cref="Finished"/>.</summary>
    public sealed record Failed(AiFailure Failure) : ClaudeCodeMessage;

    public sealed record NoConnection : ClaudeCodeMessage;

    public sealed record InterruptTaken : ClaudeCodeMessage;

    /// <param name="Failure">Null when the answer is complete.</param>
    public sealed record Finished(AiFailure? Failure, string Said) : ClaudeCodeMessage;

    public sealed record Other : ClaudeCodeMessage;
}
