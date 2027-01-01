using System.Collections.Concurrent;

namespace Sarv.Board.Tests;

/// <summary>Takes the place of the thread of the windows: what is queued runs in turn, and an await comes back to it.</summary>
internal sealed class OneThread : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<Action> _queue = [];
    private readonly Thread _thread;

    public OneThread()
    {
        _thread = new(() =>
        {
            SetSynchronizationContext(this);
            foreach (var action in _queue.GetConsumingEnumerable())
            {
                action();
            }
        }) { IsBackground = true };
        _thread.Start();
    }

    public bool Queue(Action action) => !_queue.IsAddingCompleted && _queue.TryAdd(action);

    public override void Post(SendOrPostCallback d, object? state) => Queue(() => d(state));

    /// <summary>Runs this there, after everything that was queued before.</summary>
    public T Get<T>(Func<T> from)
    {
        var result = new TaskCompletionSource<T>();
        Queue(() =>
        {
            try
            {
                result.SetResult(from());
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
        });
        return result.Task.GetAwaiter().GetResult();
    }

    public void Do(Action action) => Get(() =>
    {
        action();
        return true;
    });

    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join();
    }
}
