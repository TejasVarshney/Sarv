namespace Sarv.Windows.Sound;

/// <summary>
/// Windows needs 200 to 300 ms to get a microphone or loudspeaker ready. While something else in the app holds the same
/// device, it takes 20. This holds it for a while without using it.
/// </summary>
internal sealed class KeptReady : IDisposable
{
    private readonly object _gate = new();
    private readonly Func<string?, IDisposable> _hold;
    private readonly TimeSpan _length;
    private readonly ITimer _end;
    private Task<IDisposable?>? _held;

    /// <summary>The latest attempt, which can still be going on after nobody wants it any more.</summary>
    private Task _attempt = Task.CompletedTask;
    private string? _id;
    private bool _disposed;

    /// <param name="hold">Holds the device with this id, or Windows' default for null, until it is disposed.</param>
    /// <param name="length">For how long after the latest <see cref="Keep"/>.</param>
    public KeptReady(Func<string?, IDisposable> hold, TimeSpan length, TimeProvider time)
    {
        (_hold, _length) = (hold, length);
        _end = time.CreateTimer(_ => LetGo(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Holds it from now on. It does not wait.</summary>
    public void Keep(string? id)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_held is null || _id != id)
            {
                LetGo();
                if (!_attempt.IsCompleted)
                {
                    // The driver hangs. Asking again would only tie up one thread after another.
                    return;
                }

                _id = id;
                _attempt = _held = Task.Run(() => TryHold(id));
            }

            _end.Change(_length, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Ends when the device is ready or could not be got ready. At once when nobody is getting it ready.</summary>
    public Task WhenReady(string? id)
    {
        lock (_gate)
        {
            return _held is not null && _id == id ? _held : Task.CompletedTask;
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

    private IDisposable? TryHold(string? id)
    {
        try
        {
            return _hold(id);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Using the device will say what is wrong, if it comes to that.
            return null;
        }
    }

    private void LetGo()
    {
        lock (_gate)
        {
            _held?.ContinueWith(held => held.Result?.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            _held = null;
        }
    }
}
