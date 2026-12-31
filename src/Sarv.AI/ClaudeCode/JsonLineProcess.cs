using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Sarv.AI.ClaudeCode;

internal sealed class JsonLineProcess : IJsonLineProcess
{
    private const int KeptErrorText = 2000;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly TimeSpan TimeToExit = TimeSpan.FromMilliseconds(500);

    private readonly Process _process;
    private readonly StringBuilder _errors = new();
    private Task _writing = Task.CompletedTask;

    public JsonLineProcess(string file, IEnumerable<string> arguments, string folder)
    {
        _process = new Process
        {
            StartInfo = new ProcessStartInfo(file, arguments)
            {
                WorkingDirectory = folder,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = Utf8,
                StandardOutputEncoding = Utf8,
                StandardErrorEncoding = Utf8,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };

        // Unread error output would fill its buffer and stop the program.
        _process.ErrorDataReceived += (_, e) =>
        {
            lock (_errors)
            {
                if (e.Data is not null && _errors.Length < KeptErrorText)
                {
                    _errors.AppendLine(e.Data);
                }
            }
        };
        _process.Start();
        _process.BeginErrorReadLine();
    }

    public Task WriteAsync(string line, CancellationToken ct) => _writing = WriteLineAsync(line, ct);

    private async Task WriteLineAsync(string line, CancellationToken ct)
    {
        await _process.StandardInput.WriteAsync((line + "\n").AsMemory(), ct);
        await _process.StandardInput.FlushAsync(ct);
    }

    public async IAsyncEnumerable<string> ReadAsync([EnumeratorCancellation] CancellationToken ct)
    {
        while (await _process.StandardOutput.ReadLineAsync(ct) is { } line)
        {
            yield return line;
        }

        await _process.WaitForExitAsync(ct);
        if (_process.ExitCode != 0)
        {
            lock (_errors)
            {
                throw new IOException($"It ended with code {_process.ExitCode}. {_errors}".Trim());
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_writing.IsCompleted)
        {
            // It is not reading, so it would not notice that its input closes.
            Kill();
            await _writing.ContinueWith(_ => { }, TaskScheduler.Default);
        }

        try
        {
            // The program ends by itself when its input closes.
            _process.StandardInput.Close();
            using var patience = new CancellationTokenSource(TimeToExit);
            await _process.WaitForExitAsync(patience.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException)
        {
            Kill();
        }

        _process.Dispose();
    }

    private void Kill()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It ended on its own in the meantime.
        }
    }
}
