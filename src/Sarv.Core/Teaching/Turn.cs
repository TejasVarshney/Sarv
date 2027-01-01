using Sarv.Core.Listening;
using Sarv.Core.Seeing;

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

    /// <summary>Whether it asks for the rest of the answer before.</summary>
    public bool GoesOn { get; set; }

    /// <summary>Whether the same question was asked before, and this is another try, or asks for the rest.</summary>
    public bool IsAgain { get; set; }

    /// <summary>Whether the question got as far as the tutor.</summary>
    public bool WasAsked { get; set; }

    /// <summary>The answer's id, once the stage knows it.</summary>
    public Guid? Answer { get; set; }

    /// <summary>What the student saw when they asked.</summary>
    public ScreenPicture? Picture { get; set; }

    /// <summary>Whether that was the board itself, or a window over it.</summary>
    public bool SeesBoard { get; set; }

    /// <summary>Who wanted the board for it. Null for an answer on the screen.</summary>
    public BoardWish? Wish { get; set; }

    /// <summary>The board coming up, when this turn needs it.</summary>
    public Task? Opening { get; set; }

    /// <summary>Whether it goes on on an open board, and has to end when the student closes that.</summary>
    public bool IsOnBoard { get; set; }

    /// <summary>Whether the board was open before it, and so may be behind another window.</summary>
    public bool FoundBoardOpen { get; set; }

    /// <summary>Whether any block of it is on the board.</summary>
    public bool HasWritten { get; set; }

    public bool OffersBoard { get; set; }

    /// <summary>The newest sentence.</summary>
    public Caption? Caption { get; private set; }

    /// <summary>The sentences the student heard or read in this answer.</summary>
    public IReadOnlyList<string> Heard { get; private set; } = [];

    /// <summary>The same for the answer before this one.</summary>
    public IReadOnlyList<string> HeardBefore { get; init; } = [];

    /// <summary>Whether anything was said or drawn.</summary>
    public bool HasShown { get; set; }

    /// <summary>Gives the AI this long from now.</summary>
    public void StartThinking(TimeSpan limit) => _tooSlow.CancelAfter(limit);

    public void StopThinking() => _tooSlow.Cancel();

    /// <summary>Call when a sentence begins, and again when it goes on without sound.</summary>
    /// <returns>Whether it is another sentence than before.</returns>
    public bool Hear(Caption caption)
    {
        var isNew = Caption?.Text != caption.Text || Caption.IsSpoken == caption.IsSpoken;
        if (isNew)
        {
            Heard = [.. Heard, caption.Text];
        }

        Caption = caption;
        return isNew;
    }

    /// <summary>Starts something the student would notice, unless the turn is over.</summary>
    /// <exception cref="OperationCanceledException">It is over.</exception>
    public void Do(Action start)
    {
        if (!TryDo(start))
        {
            throw new OperationCanceledException("This answer is over.");
        }
    }

    /// <summary>The same for where it does not matter whether it is over.</summary>
    public bool TryDo(Action start)
    {
        lock (_gate)
        {
            if (!_isFinished)
            {
                start();
            }

            return !_isFinished;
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

        // Whatever fails in one part, the others still have to be told, above all the microphone.
        Teacher.Guarded(_over.Cancel);
        actions.ForEach(Teacher.Guarded);
    }
}
