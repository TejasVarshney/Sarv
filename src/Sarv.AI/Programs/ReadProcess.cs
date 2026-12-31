using System.Threading.Channels;

namespace Sarv.AI.Programs;

/// <summary>A process whose output is always being read, whether or not a question is waiting for it.</summary>
internal sealed class ReadProcess<TMessage> : IAsyncDisposable
    where TMessage : class
{
    private readonly Channel<TMessage> _messages = Channel.CreateUnbounded<TMessage>();
    private readonly CancellationTokenSource _closing = new();
    private readonly Func<string, TMessage> _read;
    private readonly Task _reading;

    /// <param name="read">What a line of its output means. It must not throw.</param>
    public ReadProcess(IJsonLineProcess process, Func<string, TMessage> read)
    {
        (Process, _read) = (process, read);
        _reading = Task.Run(ReadAllAsync);
    }

    public IJsonLineProcess Process { get; }

    public bool HasEnded => _reading.IsCompleted;

    public string EndedBecause { get; private set; } = "";

    /// <summary>The next message, or null when the process has ended.</summary>
    public async Task<TMessage?> NextAsync(CancellationToken ct) =>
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
                _messages.Writer.TryWrite(_read(line));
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
