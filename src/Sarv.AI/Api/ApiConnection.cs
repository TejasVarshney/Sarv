using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Sarv.Core.Ai;
using Sarv.Core.Settings;

namespace Sarv.AI.Api;

/// <summary>Any API that takes the chat format that OpenAI began, at the address from the settings and with the student's own key.</summary>
public sealed class ApiConnection : IAiConnection, IDisposable
{
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(60);

    private readonly ISecretStore _secrets;
    private readonly ISettingsStore _settings;
    private readonly HttpClient _web;
    private readonly TimeSpan _patience;

    public ApiConnection(ISecretStore secrets, ISettingsStore settings)
        : this(secrets, settings, new SocketsHttpHandler { AllowAutoRedirect = false }, Silence)
    {
    }

    /// <param name="patience">How long the server may send nothing.</param>
    internal ApiConnection(ISecretStore secrets, ISettingsStore settings, HttpMessageHandler web, TimeSpan patience) =>
        (_secrets, _settings, _web, _patience) = (secrets, settings, new HttpClient(web) { Timeout = Timeout.InfiniteTimeSpan }, patience);

    internal static AiOffer Offer { get; } = new(ConnectionIds.Api, "Your own API", "", []);

    public string Id => ConnectionIds.Api;

    public async Task<AiStatus> CheckAsync(CancellationToken ct)
    {
        try
        {
            await ModelsAsync(ct);
            return new(true, null, "");
        }
        catch (AiException e)
        {
            return new(false, e.Failure, e.Message);
        }
    }

    /// <summary>The names of the models there. Empty when the server does not list them.</summary>
    /// <exception cref="AiException">It cannot be used.</exception>
    public async Task<IReadOnlyList<string>> ModelsAsync(CancellationToken ct)
    {
        var access = Access();
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(_patience);
        try
        {
            using var asking = access.Ask(HttpMethod.Get, "/models");
            if (access.Address.Host == "api.anthropic.com" && access.Key is { } key)
            {
                // Its list is not part of what it offers in OpenAI's format.
                asking.Headers.Authorization = null;
                asking.Headers.Add("x-api-key", key);
                asking.Headers.Add("anthropic-version", "2023-06-01");
            }

            using var answer = await _web.SendAsync(asking, patience.Token);
            if (answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
            {
                return [];
            }

            var body = await answer.Content.ReadAsStringAsync(patience.Token);
            if (!answer.IsSuccessStatusCode)
            {
                throw ApiFailure.Of(answer.StatusCode, body, access.Key);
            }

            using var list = JsonDocument.Parse(body);
            return [.. list.RootElement.GetProperty("data").EnumerateArray().Select(m => m.GetProperty("id").GetString()!.Replace("models/", "", StringComparison.Ordinal)).Order()];
        }
        catch (Exception e) when (ApiFailure.Of(e, ct) is { } failure)
        {
            throw failure;
        }
    }

    public Task<IAiConversation> StartAsync(AiOptions options, CancellationToken ct)
    {
        try
        {
            Access();
            return options.Model.Length > 0
                ? Task.FromResult<IAiConversation>(new ApiConversation(Access, _web, options, _patience))
                : Task.FromException<IAiConversation>(new AiException(AiFailure.Unknown, "No model is chosen."));
        }
        catch (AiException e)
        {
            return Task.FromException<IAiConversation>(e);
        }
    }

    public void Dispose() => _web.Dispose();

    /// <summary>Read anew for each question: the student may have changed it.</summary>
    /// <exception cref="AiException">There is no usable address or key.</exception>
    private ApiAccessNow Access()
    {
        var address = ApiAccess.Address(_settings.Current.ApiAddress) ?? throw new AiException(AiFailure.Unknown, "The address of the API is not a web address.");

        // Text that was copied along with the key is cut off. A key that could not be sent at all counts as none.
        var key = _secrets.Read(ApiAccess.SecretName(address))?.Trim('\uFEFF', '\u200B', ' ', '\r', '\n', '\t');
        if (string.IsNullOrEmpty(key))
        {
            // Programs on this PC mostly want none.
            return address.IsLoopback ? new(address, null) : throw new AiException(AiFailure.SignedOut, "There is no API key.");
        }

        return key.All(c => c is > ' ' and < '\u007F')
            ? new(address, key)
            : throw new AiException(AiFailure.SignedOut, "The API key holds characters that no key has.");
    }
}

internal sealed record ApiAccessNow(Uri Address, string? Key)
{
    public HttpRequestMessage Ask(HttpMethod method, string path) => new(method, Address.ToString().TrimEnd('/') + path)
    {
        Headers = { Authorization = Key is null ? null : new AuthenticationHeaderValue("Bearer", Key) },
    };
}
