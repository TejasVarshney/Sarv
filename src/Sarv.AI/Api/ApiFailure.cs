using System.Net;
using System.Text.Json;
using Sarv.Core.Ai;

namespace Sarv.AI.Api;

/// <summary>Says what a failure means for the student. Every provider words it in its own way.</summary>
internal static class ApiFailure
{
    private const int MostWords = 300;

    /// <returns>Null when the question was cancelled, or for a mistake in this app.</returns>
    public static AiException? Of(Exception e, CancellationToken ct) => e switch
    {
        AiException known => known,
        OperationCanceledException when ct.IsCancellationRequested => null,
        OperationCanceledException or HttpRequestException or IOException => new(AiFailure.Offline, "The API could not be reached."),

        // Something else answered, such as the sign-in page of a public Wi-Fi.
        JsonException or KeyNotFoundException or InvalidOperationException => new(AiFailure.Unknown, "This address does not answer as an API does."),
        _ => null,
    };

    /// <param name="key">Is taken out of the provider's words, should they repeat it.</param>
    public static AiException Of(HttpStatusCode status, string body, string? key)
    {
        var words = Words(body) ?? $"The API answered with an error {(int)status}.";
        words = string.IsNullOrEmpty(key) ? words : words.Replace(key, "(key)", StringComparison.Ordinal);
        return new(Kind(status, words), words.Length > MostWords ? words[..MostWords] + "…" : words);
    }

    private static AiFailure Kind(HttpStatusCode status, string words) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AiFailure.SignedOut,
        HttpStatusCode.TooManyRequests or HttpStatusCode.PaymentRequired => AiFailure.UsageLimit,

        // Google and xAI say it with a plain "bad request". So does Anthropic when the credit is used up.
        HttpStatusCode.BadRequest when words.Contains("API key", StringComparison.OrdinalIgnoreCase) => AiFailure.SignedOut,
        HttpStatusCode.BadRequest when words.Contains("credit balance", StringComparison.OrdinalIgnoreCase) => AiFailure.UsageLimit,
        _ => AiFailure.Unknown,
    };

    /// <summary>From {"error":{"message":…}}, {"error":…}, {"detail":…} or {"message":…}, which may also be the first of a list.</summary>
    private static string? Words(string body)
    {
        try
        {
            using var read = JsonDocument.Parse(body);
            var said = read.RootElement;
            said = said.ValueKind == JsonValueKind.Array && said.GetArrayLength() > 0 ? said[0] : said;
            foreach (var name in new[] { "error", "message", "detail" })
            {
                if (said.ValueKind == JsonValueKind.Object && said.TryGetProperty(name, out var inner))
                {
                    said = inner;
                }
            }

            return said.ValueKind == JsonValueKind.String ? said.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
