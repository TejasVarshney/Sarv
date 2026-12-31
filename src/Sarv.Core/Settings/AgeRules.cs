namespace Sarv.Core.Settings;

public static class ConnectionIds
{
    public const string ClaudeCode = "claude-code";
    public const string Codex = "codex";
    public const string Api = "api";
}

/// <summary>Which AIs a student of this age may use, best first. The reasons are in section 6 of the design.</summary>
public static class AgeRules
{
    /// <summary>
    /// Whether Sarv asks who uses it. Off while the owner tries Sarv out: then it is taken for an adult's. It has to be
    /// on before anyone else gets Sarv, see docs/before-shipping.md.
    /// </summary>
    public static bool IsAsked => false;

    public static IReadOnlyList<string> Allowed(AgeBand age) => age switch
    {
        AgeBand.Under13 => [ConnectionIds.Api],
        AgeBand.From13To17 => [ConnectionIds.Api, ConnectionIds.Codex],
        AgeBand.Adult => [ConnectionIds.ClaudeCode, ConnectionIds.Codex, ConnectionIds.Api],
        _ => [],
    };
}
