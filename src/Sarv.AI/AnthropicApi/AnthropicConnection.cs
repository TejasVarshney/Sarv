using Anthropic;
using Sarv.Core.Ai;
using Sarv.Core.Settings;

namespace Sarv.AI.AnthropicApi;

/// <summary>Anthropic's API, paid with the student's own key.</summary>
public sealed class AnthropicConnection : IAiConnection
{
    internal const string SecretName = "anthropic-api-key";

    private readonly ISecretStore _secrets;
    private readonly TimeSpan _patience;
    private readonly int _retries;

    public AnthropicConnection(ISecretStore secrets, Uri? address = null)
        : this(secrets, address, null)
    {
    }

    /// <param name="patience">How long the server may send nothing.</param>
    /// <param name="retries">How often a request is sent again after a failure that may pass.</param>
    internal AnthropicConnection(ISecretStore secrets, Uri? address, TimeSpan? patience, int retries = 2) =>
        (_secrets, Address, _patience, _retries) =
            (secrets, address ?? new("https://api.anthropic.com"), patience ?? TimeSpan.FromSeconds(60), retries);

    internal static AiOffer Offer { get; } = new(
        ConnectionIds.AnthropicApi, "Anthropic API", "claude-sonnet-5-6",
        [
            new("claude-sonnet-5-6", "Sonnet 5.6"),
            new("claude-haiku-5-5", "Haiku 5.5: faster, less exact"),
            new("claude-opus-5-6", "Opus 5.6"),
        ]);

    internal Uri Address { get; }

    public string Id => ConnectionIds.AnthropicApi;

    public async Task<AiStatus> CheckAsync(CancellationToken ct)
    {
        string? key = null;
        try
        {
            key = Key();
            using var client = Client(key);
            await client.Models.List(cancellationToken: ct);
            return new(true, null, "");
        }
        catch (Exception e) when (AnthropicFailure.Of(e, key, ct) is { } failure)
        {
            return new(false, failure.Failure, failure.Message);
        }
    }

    public Task<IAiConversation> StartAsync(AiOptions options, CancellationToken ct)
    {
        try
        {
            Key();
            return Task.FromResult<IAiConversation>(new AnthropicConversation(Key, Client, options));
        }
        catch (AiException e)
        {
            return Task.FromException<IAiConversation>(e);
        }
    }

    /// <summary>Text that was copied along with the key is cut off. A key that could not be sent at all counts as none.</summary>
    /// <exception cref="AiException">There is no usable key.</exception>
    private string Key()
    {
        var key = _secrets.Read(SecretName)?.Trim().Trim('\uFEFF', '\u200B').Trim();
        if (string.IsNullOrEmpty(key))
        {
            throw new AiException(AiFailure.SignedOut, "There is no API key.");
        }

        return key.All(c => c is > ' ' and < '\u007F')
            ? key
            : throw new AiException(AiFailure.SignedOut, "The API key holds characters that no key has.");
    }

    /// <summary>
    /// Everything that the package would otherwise take from Windows' settings is said here: another key, another
    /// address, and whether questions are written to a log.
    /// </summary>
    private AnthropicClient Client(string key) => new()
    {
        ApiKey = key,
        BaseUrl = Address.ToString().TrimEnd('/'),
        MaxRetries = _retries,
        Timeout = _patience,
        StreamIdleTimeout = _patience,
        OpenTelemetry = false,
    };
}
