using System.Diagnostics;
using System.Text.Json;
using Sarv.Core.Ai;

namespace Sarv.AI.ClaudeCode;

/// <summary>
/// The student's own installed copy of Claude Code, unmodified and with its tools switched off. Its sign-in is
/// never read, only asked about.
/// </summary>
public sealed class ClaudeCodeConnection : IAiConnection
{
    private readonly string _privateFolder;
    private readonly Func<string?> _find;
    private readonly Func<string, IReadOnlyList<string>, CancellationToken, Task<(int Exit, string Output)>> _run;

    /// <param name="privateFolder">The app's own data folder. Each conversation gets an empty folder inside it.</param>
    public ClaudeCodeConnection(string privateFolder)
        : this(privateFolder, FindOnPath, RunAsync)
    {
    }

    internal ClaudeCodeConnection(
        string privateFolder, Func<string?> find, Func<string, IReadOnlyList<string>, CancellationToken, Task<(int Exit, string Output)>> run) =>
        (_privateFolder, _find, _run) = (privateFolder, find, run);

    public string Id => "claude-code";

    public async Task<AiStatus> CheckAsync(CancellationToken ct)
    {
        if (_find() is not { } claude)
        {
            return new(false, AiFailure.NotInstalled, "Claude Code was not found on this PC.");
        }

        var version = await _run(claude, ["--version"], ct);
        var account = await _run(claude, ["auth", "status"], ct);
        return IsSignedIn(account.Output) switch
        {
            true => new(true, null, version.Output.Trim()),
            false => new(false, AiFailure.SignedOut, "Claude Code is not signed in."),
            null => new(false, AiFailure.Unknown, "Claude Code did not say whether it is signed in."),
        };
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
                () => new JsonLineProcess(claude, Arguments(options.Model, instructions), empty), cleanUp: () => Delete(folder));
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

    private static string? FindOnPath() =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(Path.IsPathFullyQualified)
            .Select(folder => Path.Combine(folder, "claude.exe"))
            .FirstOrDefault(File.Exists);

    private static async Task<(int Exit, string Output)> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        using var process = Process.Start(new ProcessStartInfo(file, arguments)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        process.StandardInput.Close();
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            return (process.ExitCode, output);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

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
