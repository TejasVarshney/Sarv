namespace Sarv.Windows.Sound;

/// <summary>A loudspeaker that is set up before the sound for it is made. There is one at most.</summary>
internal sealed class SpareOutput : IDisposable
{
    private readonly object _gate = new();
    private readonly Func<Task<ISoundOutput>> _open;
    private readonly TimeSpan _length;
    private readonly ITimer _end;
    private Task<ISoundOutput>? _output;
    private bool _disposed;

    /// <param name="open">Sets one up.</param>
    /// <param name="length">After this it is let go again when nobody took it.</param>
    public SpareOutput(Func<Task<ISoundOutput>> open, TimeSpan length, TimeProvider time)
    {
        (_open, _length) = (open, length);
        _end = time.CreateTimer(_ => LetGo(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>It does not wait.</summary>
    public void Keep()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _output ??= Task.Run(_open);
            _end.Change(_length, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>The caller disposes it. Null when there is none, or when setting it up failed: then it is to be tried anew.</summary>
    public Task<ISoundOutput>? Take()
    {
        lock (_gate)
        {
            var taken = _output;
            _output = null;
            return taken is { IsFaulted: true } ? null : taken;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            LetGo();
        }

        _end.Dispose();
    }

    private void LetGo()
    {
        lock (_gate)
        {
            _output?.ContinueWith(
                output =>
                {
                    if (output.Exception is null)
                    {
                        output.Result.Dispose();
                    }
                },
                CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            _output = null;
        }
    }
}
