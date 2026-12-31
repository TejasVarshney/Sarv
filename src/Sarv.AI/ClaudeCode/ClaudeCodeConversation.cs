using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Channels;
using Sarv.Core.Ai;

namespace Sarv.AI.ClaudeCode;

/// <summary>
/// Talks to one Claude Code process, kept running between questions so that each answer starts quickly. If the
/// process ends, the next question starts a new one, which does not remember the earlier questions.
/// </summary>
internal sealed class ClaudeCodeConversation(Func<IJsonLineProcess> start, TimeSpan? interruptWait = null, Action? cleanUp = null)
    : IAiConversation
{
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly TimeSpan _interruptWait = interruptWait ?? TimeSpan.FromSeconds(2);
    private volatile Running? _running;
    private int _busy;
    private volatile bool _wasAsked;
    private volatile bool _closed;

    public bool Remembers => !_wasAsked || _running is { HasEnded: false };

    /// <summary>Starts the process now, so the first question does not have to wait for it.</summary>
    /// <exception cref="AiException">It cannot be started.</exception>
    public void WarmUp()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        try
        {
            _running ??= new(start());
        }
        catch (Win32Exception e)
        {
            const int fileNotFound = 2, pathNotFound = 3;
            throw new AiException(
                e.NativeErrorCode is fileNotFound or pathNotFound ? AiFailure.NotInstalled : AiFailure.Unknown,
                $"Claude Code could not be started. {e.Message}");
        }
    }

    public async IAsyncEnumerable<string> SendAsync(AiTurn turn, [EnumeratorCancellation] CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            throw new InvalidOperationException("Ask one question at a time.");
        }

        var over = false;
        try
        {
            var running = await AskAsync(Line(turn), ct);
            AiFailure? reason = null;
            while (!over)
            {
                switch (await running.NextAsync(ct))
                {
                    case ClaudeCodeMessage.TextPiece piece:
                        yield return piece.Text;
                        break;
                    case ClaudeCodeMessage.Failed failed:
                        reason = failed.Failure;
                        break;
                    case ClaudeCodeMessage.NoConnection:
                        over = true;
                        await StopAsync();
                        throw new AiException(AiFailure.Offline, "Claude Code cannot reach the internet.");
                    case ClaudeCodeMessage.Finished finished:
                        over = true;
                        if (finished.Failure is { } failure)
                        {
                            if ((reason ?? failure) == AiFailure.SignedOut)
                            {
                                // A new process is sure to notice when the student has signed in again.
                                await StopAsync();
                            }

                            throw new AiException(reason ?? failure, finished.Said);
                        }

                        break;
                    case null:
                        over = true;
                        await StopAsync();
                        throw new AiException(
                            reason ?? AiFailure.Unknown, $"Claude Code stopped in the middle of an answer. {running.EndedBecause}".Trim());
                }
            }
        }
        finally
        {
            if (!over)
            {
                await InterruptAsync();
            }

            Volatile.Write(ref _busy, 0);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _closed = true;
        await StopAsync();
        cleanUp?.Invoke();
    }

    private static string Line(AiTurn turn)
    {
        var content = new List<object>();
        if (turn.Image is { } image)
        {
            content.Add(new { type = "image", source = new { type = "base64", media_type = "image/png", data = Convert.ToBase64String(image.Png) } });
        }

        content.Add(new { type = "text", text = turn.Text });
        return JsonSerializer.Serialize(new { type = "user", message = new { role = "user", content } }, Plain);
    }

    /// <summary>Hands over the question and returns the process that took it.</summary>
    private async Task<Running> AskAsync(string question, CancellationToken ct)
    {
        if (_running is { HasEnded: true })
        {
            await StopAsync();
        }

        for (var firstTry = true; ; firstTry = false)
        {
            ct.ThrowIfCancellationRequested();
            WarmUp();
            var running = _running!;
            try
            {
                await running.Process.WriteAsync(question, CancellationToken.None).WaitAsync(ct);
                _wasAsked = true;
                return running;
            }
            catch (OperationCanceledException)
            {
                // Half a question may have been handed over, which would spoil the next one.
                await StopAsync();
                throw;
            }
            catch (IOException)
            {
                // It may have ended just now, before we noticed. A new one gets one try.
                var why = await running.WhyItEndedAsync();
                await StopAsync();
                if (!firstTry)
                {
                    throw new AiException(AiFailure.Unknown, $"Claude Code ended before it took the question. {why}".Trim());
                }
            }
        }
    }

    /// <summary>Stops the current answer and reads what is left of it, so none of it shows up in the next one.</summary>
    private async Task InterruptAsync()
    {
        if (_running is null)
        {
            return;
        }

        try
        {
            var request = new { type = "control_request", request_id = Guid.NewGuid().ToString("N"), request = new { subtype = "interrupt" } };
            await _running.Process.WriteAsync(JsonSerializer.Serialize(request), CancellationToken.None);

            using var patience = new CancellationTokenSource(_interruptWait);
            for (bool taken = false, finished = false; !(taken && finished);)
            {
                var message = await _running.NextAsync(patience.Token);
                taken |= message is ClaudeCodeMessage.InterruptTaken;
                finished |= message is ClaudeCodeMessage.Finished;
                if (message is null)
                {
                    await StopAsync();
                    return;
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException)
        {
            await StopAsync();
        }
    }

    private async Task StopAsync()
    {
        if (_running is { } running)
        {
            _running = null;
            await running.DisposeAsync();
        }
    }

    /// <summary>A process whose output is always being read, whether or not a question is waiting for it.</summary>
    private sealed class Running : IAsyncDisposable
    {
        private readonly Channel<ClaudeCodeMessage> _messages = Channel.CreateUnbounded<ClaudeCodeMessage>();
        private readonly CancellationTokenSource _closing = new();
        private readonly Task _reading;

        public Running(IJsonLineProcess process)
        {
            Process = process;
            _reading = Task.Run(ReadAllAsync);
        }

        public IJsonLineProcess Process { get; }

        public bool HasEnded => _reading.IsCompleted;

        public string EndedBecause { get; private set; } = "";

        /// <summary>The next message, or null when the process has ended.</summary>
        public async Task<ClaudeCodeMessage?> NextAsync(CancellationToken ct) =>
            await _messages.Reader.WaitToReadAsync(ct) && _messages.Reader.TryRead(out var message) ? message : null;

        public async Task<string> WhyItEndedAsync()
        {
            await Task.WhenAny(_reading, Task.Delay(TimeSpan.FromSeconds(1)));
            return EndedBecause;
        }

        public async ValueTask DisposeAsync()
        {
            _closing.Cancel();
            await Process.DisposeAsync();
            await _reading;
            _closing.Dispose();
        }

        private async Task ReadAllAsync()
        {
            try
            {
                await foreach (var line in Process.ReadAsync(_closing.Token))
                {
                    _messages.Writer.TryWrite(ClaudeCodeMessage.Read(line));
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
                EndedBecause = e is IOException ? e.Message : "";
            }
            finally
            {
                _messages.Writer.TryComplete();
            }
        }
    }
}
