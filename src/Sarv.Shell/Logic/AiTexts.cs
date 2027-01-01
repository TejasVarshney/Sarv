using System.Globalization;
using Sarv.Core.Ai;
using Sarv.Core.Settings;

namespace Sarv.Shell.Logic;

/// <summary>Says in the student's words how an AI is doing. Sarv never signs in for them; it says where to do that.</summary>
internal static class AiTexts
{
    /// <param name="keyIsAbove">Whether the box for the key stands above this on the page, not below.</param>
    public static string State(string connection, AiStatus status, bool keyIsAbove = false) => status switch
    {
        { Ready: true } => Texts.Get(Text.AiReady),
        { Problem: AiFailure.NotInstalled or AiFailure.SignedOut } => Texts.Get((connection, status.Problem) switch
        {
            (ConnectionIds.ClaudeCode, AiFailure.NotInstalled) => Text.ClaudeCodeMissing,
            (ConnectionIds.ClaudeCode, _) => Text.ClaudeCodeSignedOut,
            (ConnectionIds.Codex, AiFailure.NotInstalled) => Text.CodexMissing,
            (ConnectionIds.Codex, _) => Text.CodexSignedOut,
            _ => keyIsAbove ? Text.ApiKeyMissingAbove : Text.ApiKeyMissing,
        }),
        { Problem: AiFailure.Offline } => Texts.Get(Text.Offline),
        { Problem: AiFailure.UsageLimit } => Texts.Get(Text.UsageLimit),
        _ => Texts.Get(Text.AiNotReachable, status.Detail).Trim(),
    };

    public static string Test(AiTestResult result) => result switch
    {
        { Works: false } => Texts.Get(Text.TestFailed, result.Problem ?? "").Trim(),
        { DrawsWell: true } => Texts.Get(Text.TestGood, Seconds(result.FirstLine)),
        _ => Texts.Get(Text.TestDrawsBadly, Seconds(result.FirstLine)),
    };

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("F1", CultureInfo.CurrentCulture);
}
