using System.ComponentModel;
using System.Diagnostics;
using Sarv.Core.Ai;

namespace Sarv.AI.Programs;

/// <summary>How to start an installed program.</summary>
/// <param name="FirstArguments">What comes before our own arguments, such as the script that node runs.</param>
internal sealed record ProgramStart(string File, IReadOnlyList<string> FirstArguments)
{
    /// <param name="withoutNames">Environment variables that start with these are not passed on.</param>
    public ProcessStartInfo Info(IEnumerable<string> arguments, string? folder, params string[] withoutNames)
    {
        var info = new ProcessStartInfo(File, [.. FirstArguments, .. arguments]) { WorkingDirectory = folder ?? "" };
        foreach (var name in info.Environment.Keys.ToList())
        {
            if (withoutNames.Any(start => name.StartsWith(start, StringComparison.OrdinalIgnoreCase)))
            {
                info.Environment.Remove(name);
            }
        }

        return info;
    }

    /// <summary>Runs it to its end and returns what it wrote.</summary>
    /// <exception cref="Win32Exception">It cannot be started.</exception>
    /// <exception cref="TimeoutException">It did not end within the limit, and was stopped.</exception>
    public async Task<(int Exit, string Output)> AskAsync(
        IEnumerable<string> arguments, string[] withoutNames, TimeSpan limit, CancellationToken ct)
    {
        var info = Info(arguments, folder: null, withoutNames);
        info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = true;
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(limit);
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(patience.Token);
            await process.WaitForExitAsync(patience.Token);
            return (process.ExitCode, output);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"{Path.GetFileName(File)} did not answer.");
        }
    }

    /// <summary>What it means when Windows cannot start a program.</summary>
    public static AiFailure Failure(Win32Exception e)
    {
        const int fileNotFound = 2, pathNotFound = 3;
        return e.NativeErrorCode is fileNotFound or pathNotFound ? AiFailure.NotInstalled : AiFailure.Unknown;
    }
}
