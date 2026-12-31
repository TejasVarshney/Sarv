using System.Net;
using System.Text.Json;
using Anthropic.Exceptions;
using Sarv.Core.Ai;

namespace Sarv.AI.AnthropicApi;

/// <summary>Says what a failure of the package means for the student.</summary>
internal static class AnthropicFailure
{
    /// <param name="key">Is taken out of the provider's words, should they repeat it.</param>
    /// <returns>Null when the question was cancelled, or for a mistake in this app.</returns>
    public static AiException? Of(Exception e, string? key, CancellationToken ct) => e switch
    {
        AiException known => known,
        OperationCanceledException when ct.IsCancellationRequested => null,
        OperationCanceledException or AnthropicIOException or HttpRequestException or IOException =>
            new(AiFailure.Offline, "The Anthropic API could not be reached."),
        AnthropicServiceException service => new(Kind(service), Words(service, key)),

        // The answer stopped before its end, or something else answered, such as the sign-in page of a public Wi-Fi.
        AnthropicInvalidDataException or JsonException => new(AiFailure.Offline, "The connection broke in the middle of the answer."),
        AnthropicException => new(AiFailure.Unknown, "The Anthropic API could not be used."),
        _ => null,
    };

    /// <summary>The provider did not accept what was sent, so sending the same talk again would fail again.</summary>
    public static bool IsNotAccepted(Exception e) =>
        e is AnthropicApiException { StatusCode: HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge };

    private static AiFailure Kind(AnthropicServiceException e) => e.Type?.Raw() switch
    {
        "authentication_error" or "permission_error" => AiFailure.SignedOut,
        "rate_limit_error" or "billing_error" => AiFailure.UsageLimit,

        // An account without credit gets a plain "invalid request". Only the words tell it apart.
        "invalid_request_error" when e.ApiMessage?.Contains("credit balance", StringComparison.OrdinalIgnoreCase) == true => AiFailure.UsageLimit,
        _ => (e as AnthropicApiException)?.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AiFailure.SignedOut,
            HttpStatusCode.TooManyRequests or HttpStatusCode.PaymentRequired => AiFailure.UsageLimit,
            _ => AiFailure.Unknown,
        },
    };

    private static string Words(AnthropicServiceException e, string? key)
    {
        var words = e.ApiMessage ?? $"The Anthropic API answered with an error {(int?)(e as AnthropicApiException)?.StatusCode}.";
        return key is null ? words : words.Replace(key, "(key)", StringComparison.Ordinal);
    }
}
