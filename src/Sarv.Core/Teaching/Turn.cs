using Sarv.Core.Listening;

namespace Sarv.Core.Teaching;

/// <summary>One question and its answer. Once it is over, it can no longer say, draw or show anything.</summary>
internal sealed class Turn
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _over = new();
    private readonly CancellationTokenSource _tooSlow;
    private readonly CancellationTokenSource _either;
    private readonly List<Action> _whenOver = [];
    private volatile bool _isFinished;

    public Turn(TimeProvider time)
    {
        _tooSlow = new CancellationTokenSource(Timeout.InfiniteTimeSpan, time);
        _either = CancellationTokenSource.CreateLinkedTokenSource(_over.Token, _tooSlow.Token);
    }

    /// <summary>Ends waiting for the AI and other parts, when the turn is over or they take too long.</summary>
    public CancellationToken Token => _either.Token;

    /// <summary>Only when the turn is over: what has arrived is still said and drawn when the AI is too slow.</summary>
    public CancellationToken OverToken => _over.Token;

    public bool IsOver => _isFinished;

    /// <summary>The microphone, when the student is speaking.</summary>
    public Task<IRecording>? Sound { get; set; }

    public string? Question { get; set; }

    /// <summary>The answer's id, once the stage knows it.</summary>
    public Guid? Answer { get; set; }

    /// <summary>The newest sentence.</summary>
    public string? Caption { get; set; }

    /// <summary>Whether anything was said or drawn.</summary>
    public bool HasShown { get; set; }

    /// <summary>Gives the AI this long from now.</summary>
    public void StartThinking(TimeSpan limit) => _tooSlow.CancelAfter(limit);

    public void StopThinking() => _tooSlow.Cancel();

    /// <summary>Starts something the student would notice, unless the turn is over.</summary>
    /// <exception cref="OperationCanceledException">It is over.</exception>
    public void Do(Action start)
    {
        lock (_gate)
        {
            if (_isFinished)
            {
                throw new OperationCanceledException("This answer is over.");
            }

            start();
        }
    }

    public void WhenOver(Action action)
    {
        lock (_gate)
        {
            if (!IsOver)
            {
                _whenOver.Add(action);
                return;
            }
        }

        action();
    }

    public void Finish()
    {
        List<Action> actions;
        lock (_gate)
        {
            // Nothing new can start from here on. Cancelling runs other people's code, so it waits for the gate to open.
            if (_isFinished)
            {
                return;
            }

            _isFinished = true;
            actions = [.. _whenOver];
        }

        _tooSlow.CancelAfter(Timeout.InfiniteTimeSpan);
        _over.Cancel();
        actions.ForEach(a => a());
    }
}
