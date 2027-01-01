using Sarv.Core.Ai;
using Sarv.Core.Settings;

namespace Sarv.Fakes;

public sealed class FakeSettings(SarvSettings? start = null) : ISettingsStore
{
    public SarvSettings Current { get; private set; } = start ?? new() { Age = AgeBand.Adult };

    public event Action<SarvSettings>? Changed;

    /// <summary>Set to make saving fail until it is null again.</summary>
    public IOException? Fail { get; set; }

    public void Save(SarvSettings settings)
    {
        if (Fail is { } failure)
        {
            throw failure;
        }

        Current = settings;
        Changed?.Invoke(settings);
    }

    /// <summary>As when two threads save at the same moment, and the news of the older one comes last.</summary>
    public void TellLate(SarvSettings older) => Changed?.Invoke(older);
}

public sealed class FakeSecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _secrets = [];

    public bool Has(string name) => _secrets.ContainsKey(name);

    public string? Read(string name) => _secrets.GetValueOrDefault(name);

    public void Write(string name, string secret) => _secrets[name] = secret;

    public void Delete(string name) => _secrets.Remove(name);
}

public sealed class FakeAiChecks : IAiChecks
{
    public Dictionary<string, AiStatus> Statuses { get; } = [];

    public AiTestResult NextTest { get; set; } = new(true, true, TimeSpan.FromSeconds(1.2), null);

    public IReadOnlyList<AiOffer> Offers { get; } =
    [
        new(ConnectionIds.ClaudeCode, "Claude Code", "claude-sonnet-5-6", [new("claude-sonnet-5-6", "Sonnet 5.6"), new("claude-haiku-5-5", "Haiku 5.5")]),
        new(ConnectionIds.Codex, "Codex", "fake-codex", [new("fake-codex", "Codex")]),
        new(ConnectionIds.Api, "Your own API", "", []),
    ];

    public Task<AiStatus> CheckAsync(string connectionId, CancellationToken ct) =>
        Task.FromResult(Statuses.GetValueOrDefault(connectionId) ?? new AiStatus(true, null, "1.0"));

    public Task<IReadOnlyList<string>> ApiModelsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["model-large", "model-small"]);

    public Task<AiTestResult> TestAsync(AiChoice choice, CancellationToken ct) => Task.FromResult(NextTest);
}
