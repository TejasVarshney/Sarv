using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sarv.AI.Programs;
using Sarv.Core.Ai;
using Sarv.Core.Settings;

namespace Sarv.AI.Codex;

/// <summary>
/// The student's own installed copy of Codex, unmodified and with its tools switched off. Its sign-in is never read,
/// only asked about.
/// </summary>
public sealed partial class CodexConnection : IAiConnection
{
    private readonly string _privateFolder;
    private readonly Func<ProgramStart?> _find;
    private readonly Func<ProcessStartInfo, IJsonLineProcess> _start;
    private readonly TimeSpan _readyWait;

    /// <param name="privateFolder">The app's own data folder. Each conversation gets an empty folder inside it.</param>
    public CodexConnection(string privateFolder)
        : this(privateFolder, () => ProgramFinder.Find("codex"))
    {
    }

    internal CodexConnection(
        string privateFolder, Func<ProgramStart?> find, Func<ProcessStartInfo, IJsonLineProcess>? start = null, TimeSpan? readyWait = null) =>
        (_privateFolder, _find, _start, _readyWait) =
            (privateFolder, find, start ?? (info => new JsonLineProcess(info)), readyWait ?? TimeSpan.FromSeconds(20));

    /// <summary>Terra was the quickest in the first live questions, and circled as exactly as the others.</summary>
    internal static AiOffer Offer { get; } = new(
        ConnectionIds.Codex, "Codex", "gpt-6.1-terra",
        [new("gpt-6.1-terra", "GPT-6.1 Terra"), new("gpt-6.2-sol", "GPT-6.2 Sol"), new("gpt-6.3-astra", "GPT-6.3 Astra: slower")]);

    public string Id => ConnectionIds.Codex;

    public async Task<AiStatus> CheckAsync(CancellationToken ct)
    {
        if (_find() is not { } program)
        {
            return new(false, AiFailure.NotInstalled, "Codex was not found on this PC.");
        }

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(_readyWait);
        try
        {
            await using var codex = new CodexProcess(_start(Info(program, Directory.CreateDirectory(_privateFolder).FullName)));
            var about = await codex.OpenAsync(patience.Token);
            var answer = await codex.AskAsync("account/read", new { }, patience.Token);

            // The answer holds the student's email address too. It must not get into a log.
            return !answer.TryGetProperty("account", out var account) ? new(false, AiFailure.Unknown, "Codex did not say whether it is signed in.")
                : account.ValueKind == JsonValueKind.Object ? new(true, null, ReadVersion(about))
                : new(false, AiFailure.SignedOut, "Codex is not signed in.");
        }
        catch (Win32Exception e)
        {
            return new(false, ProgramStart.Failure(e), $"Codex could not be started. {e.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, AiFailure.Unknown, "Codex does not answer.");
        }
        catch (Exception e) when (e is AiException or IOException or UnauthorizedAccessException)
        {
            return new(false, AiFailure.Unknown, e.Message);
        }
    }

    public async Task<IAiConversation> StartAsync(AiOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var program = _find() ?? throw new AiException(AiFailure.NotInstalled, "Codex was not found on this PC.");
        return await TalkFolder.UseAsync(_privateFolder, Id, async folder =>
        {
            var conversation = new CodexConversation(
                () => _start(Info(program, folder.Empty)), options, folder.Empty, readyWait: _readyWait, cleanUp: folder.Delete);
            await conversation.WarmUpAsync(ct);
            return conversation;
        });
    }

    /// <summary>Tested on codex-cli 0.180.0. What else keeps the student's settings out is in the request that opens a talk.</summary>
    internal static ProcessStartInfo Info(ProgramStart codex, string folder) => codex.Info(
        ["app-server", "--disable", "hooks", "--disable", "plugins", "-c", "model_verbosity=\"low\""], folder, IsLeftOut);

    /// <summary>
    /// A key left in Windows' settings would be billed in place of the student's plan. CODEX_HOME stays: it says where
    /// the sign-in is.
    /// </summary>
    private static bool IsLeftOut(string name) =>
        name.StartsWith("OPENAI", StringComparison.OrdinalIgnoreCase)
        || (name.StartsWith("CODEX", StringComparison.OrdinalIgnoreCase) && !name.Equals("CODEX_HOME", StringComparison.OrdinalIgnoreCase));

    private static string ReadVersion(JsonElement about) =>
        about.TryGetProperty("userAgent", out var agent) && Version().Match(agent.GetString() ?? "") is { Success: true } version ? version.Value : "";

    [GeneratedRegex(@"\d+\.\d+\.\d+")]
    private static partial Regex Version();
}
