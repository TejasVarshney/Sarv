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
    private Running? _running;
    private int _busy;

    /// <summary>Starts the process now, so the first question does not have to wait for it.</summary>
    public void WarmUp() => _running ??= new(start());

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
            await AskAsync(Line(turn));
            AiFailure? reason = null;
            while (!over)
            {
                switch (await _running!.NextAsync(ct))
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
                            throw new AiException(reason ?? failure, finished.Said);
                        }

                        break;
                    case null:
                        over = true;
                        var why = _running.EndedBecause;
                        await StopAsync();
                        throw new AiException(reason ?? AiFailure.Unknown, $"Claude Code stopped in the middle of an answer. {why}".Trim());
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

    private async Task AskAsync(string question)
    {
        if (_running is { HasEnded: true })
        {
            await StopAsync();
        }

        // Not cancellable: half a line would spoil the next question too.
        try
        {
            WarmUp();
            await _running!.Process.WriteAsync(question, CancellationToken.None);
        }
        catch (IOException)
        {
            // It ended just now, before we noticed. A new one gets one try.
            await StopAsync();
            WarmUp();
            await _running!.Process.WriteAsync(question, CancellationToken.None);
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
