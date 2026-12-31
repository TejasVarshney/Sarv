using Sarv.Core.Ai;

namespace Sarv.Core.Settings;

/// <param name="Normal">The model used when the student did not choose one.</param>
public sealed record AiOffer(string ConnectionId, string Name, string Normal, IReadOnlyList<AiModel> Models);

public sealed record AiModel(string Id, string Name);

/// <param name="DrawsWell">Whether it circles the right things on a test picture.</param>
/// <param name="Problem">Why it does not work; null when it does.</param>
public sealed record AiTestResult(bool Works, bool DrawsWell, TimeSpan FirstLine, string? Problem);

/// <summary>What the settings page needs to know about AIs.</summary>
public interface IAiChecks
{
    /// <summary>All connections. The page shows only those that <see cref="AgeRules"/> allows.</summary>
    IReadOnlyList<AiOffer> Offers { get; }

    Task<AiStatus> CheckAsync(string connectionId, CancellationToken ct);

    /// <summary>The models that the student's own API offers. Empty when it does not say.</summary>
    /// <exception cref="Ai.AiException">It cannot be used.</exception>
    Task<IReadOnlyList<string>> ApiModelsAsync(CancellationToken ct);

    /// <summary>Asks the AI about a built-in picture. This uses a little of the student's plan or credit.</summary>
    Task<AiTestResult> TestAsync(AiChoice choice, CancellationToken ct);
}
