using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Sarv.AI.Programs;
using Sarv.Core.Ai;
using Sarv.Core.Settings;

namespace Sarv.AI.ClaudeCode;

/// <summary>
/// The student's own installed copy of Claude Code, unmodified and with its tools switched off. Its sign-in is
/// never read, only asked about.
/// </summary>
public sealed class ClaudeCodeConnection : IAiConnection
{
    private static readonly TimeSpan TimeToAnswer = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Settings that would change how it answers or who pays. A key left in Windows' settings would be billed in place
    /// of the student's plan.
    /// </summary>
    private static readonly string[] NotPassedOn = ["CLAUDE", "ANTHROPIC"];

    private readonly string _privateFolder;
    private readonly Func<ProgramStart?> _find;
    private readonly Func<ProgramStart, IReadOnlyList<string>, CancellationToken, Task<(int Exit, string Output)>> _run;

    /// <param name="privateFolder">The app's own data folder. Each conversation gets an empty folder inside it.</param>
    public ClaudeCodeConnection(string privateFolder)
        : this(privateFolder, () => ProgramFinder.Find("claude"))
    {
    }

    internal ClaudeCodeConnection(
        string privateFolder,
        Func<ProgramStart?> find,
        Func<ProgramStart, IReadOnlyList<string>, CancellationToken, Task<(int Exit, string Output)>>? run = null) =>
        (_privateFolder, _find, _run) = (privateFolder, find, run ?? RunAsync);

    internal static AiOffer Offer { get; } = new(
        ConnectionIds.ClaudeCode, "Claude Code", "claude-sonnet-5-6",
        [new("claude-sonnet-5-6", "Sonnet 5.6"), new("claude-haiku-5-5", "Haiku 5.5: faster, less exact"), new("claude-opus-5-6", "Opus 5.6")]);

    public string Id => ConnectionIds.ClaudeCode;

    public async Task<AiStatus> CheckAsync(CancellationToken ct)
    {
        if (_find() is not { } claude)
        {
            return new(false, AiFailure.NotInstalled, "Claude Code was not found on this PC.");
        }

        try
        {
            var version = await _run(claude, ["--version"], ct);
            var account = await _run(claude, ["auth", "status"], ct);
            return IsSignedIn(account.Output) switch
            {
                true => new(true, null, version.Output.Trim()),
                false => new(false, AiFailure.SignedOut, "Claude Code is not signed in."),
                null => new(false, AiFailure.Unknown, "Claude Code did not say whether it is signed in."),
            };
        }
        catch (Win32Exception e)
        {
            return new(false, ProgramStart.Failure(e), $"Claude Code could not be started. {e.Message}");
        }
        catch (TimeoutException)
        {
            return new(false, AiFailure.Unknown, "Claude Code does not answer.");
        }
    }

    public async Task<IAiConversation> StartAsync(AiOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var claude = _find() ?? throw new AiException(AiFailure.NotInstalled, "Claude Code was not found on this PC.");
        var folder = Path.Combine(_privateFolder, "claude-code", Guid.NewGuid().ToString("N"));
        try
        {
            // It runs in a folder with nothing in it. The instructions can be too long for a command line.
            var empty = Directory.CreateDirectory(Path.Combine(folder, "empty")).FullName;
            var instructions = Path.Combine(folder, "instructions.txt");
            await File.WriteAllTextAsync(instructions, options.Instructions, ct);
            var conversation = new ClaudeCodeConversation(
                () => new JsonLineProcess(Info(claude, Arguments(options.Model, instructions), empty)), cleanUp: () => Delete(folder));
            conversation.WarmUp();
            return conversation;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Delete(folder);
            throw new AiException(AiFailure.Unknown, $"The app cannot write to its own folder. {e.Message}");
        }
        catch
        {
            Delete(folder);
            throw;
        }
    }

    /// <summary>Tested on Claude Code 2.1.358.</summary>
    internal static List<string> Arguments(string model, string instructionsFile) =>
    [
        "-p", "--model", model, "--effort", "low",
        "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--include-partial-messages",
        "--system-prompt-file", instructionsFile,
        "--tools", "", "--setting-sources", "", "--strict-mcp-config", "--disable-slash-commands", "--no-session-persistence",
    ];

    /// <summary>Null when the output is not what is expected.</summary>
    private static bool? IsSignedIn(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            return document.RootElement.TryGetProperty("loggedIn", out var value) ? value.GetBoolean() : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static Task<(int Exit, string Output)> RunAsync(ProgramStart claude, IReadOnlyList<string> arguments, CancellationToken ct) =>
        claude.AskAsync(arguments, NotPassedOn, TimeToAnswer, ct);

    internal static ProcessStartInfo Info(ProgramStart claude, IEnumerable<string> arguments, string folder) =>
        claude.Info(arguments, folder, NotPassedOn);

    private static void Delete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An empty folder left behind does no harm.
        }
    }
}
