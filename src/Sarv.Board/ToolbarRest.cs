namespace Sarv.Board;

/// <summary>
/// Says when the toolbar steps back: while the teacher writes and the student does nothing. Any thread may use it, and its
/// event comes on any.
/// </summary>
internal sealed class ToolbarRest : IDisposable
{
    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(1.5);

    /// <summary>Between two blocks the teacher only speaks, and that is not the end.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly ITimer _alarm;
    private TimeSpan _stirred;
    private TimeSpan _ended;
    private bool _writes;
    private bool _isUsed;
    private bool _isAway;

    public ToolbarRest(TimeProvider time)
    {
        _time = time;
        _stirred = Now;
        _alarm = time.CreateTimer(_ => Look(null), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary><see cref="IsAway"/> changed.</summary>
    public event Action? Changed;

    public bool IsAway
    {
        get
        {
            lock (_gate)
            {
                return _isAway;
            }
        }
    }

    public bool TeacherWrites
    {
        set => Look(() => (_writes, _ended) = (value, _writes && !value ? Now : _ended));
    }

    /// <summary>The pointer is on it, or it is the way out of something.</summary>
    public bool IsUsed
    {
        set => Look(() => (_isUsed, _stirred) = (value, Now));
    }

    private TimeSpan Now => _time.GetElapsedTime(0);

    /// <summary>The student moved the pointer or pressed a key.</summary>
    public void Stir() => Look(() => _stirred = Now);

    public void Dispose() => _alarm.Dispose();

    private void Look(Action? change)
    {
        bool hasChanged;
        lock (_gate)
        {
            change?.Invoke();
            var now = Now;
            var rests = !_isUsed && now - _stirred >= Rest;
            var isAway = rests && (_writes || (_isAway && now - _ended < Pause));
            (hasChanged, _isAway) = (isAway != _isAway, isAway);

            // While it only waits for the teacher to write, there is nothing to look at.
            TimeSpan? next = _writes && !_isUsed && !rests ? _stirred + Rest : isAway && !_writes ? _ended + Pause : null;
            _alarm.Change(next is { } at ? at - now : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        if (hasChanged)
        {
            Changed?.Invoke();
        }
    }
}
