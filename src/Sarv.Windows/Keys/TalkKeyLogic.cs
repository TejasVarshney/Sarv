using Sarv.Core.Listening;

namespace Sarv.Windows.Keys;

/// <summary>
/// Decides what the keys mean. It is told about every key and never touches Windows itself, so it can be tested without
/// a keyboard. Any thread may use it. Events are raised while it is locked: only pass them on.
/// </summary>
internal sealed class TalkKeyLogic : IDisposable
{
    private const ushort Shift = 0x10, Ctrl = 0x11, Alt = 0x12, Escape = 0x1B, LeftWin = 0x5B, RightWin = 0x5C;
    private const ushort LeftShift = 0xA0, RightShift = 0xA1, LeftCtrl = 0xA2, RightCtrl = 0xA3, LeftAlt = 0xA4, RightAlt = 0xA5;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromMilliseconds(100);

    /// <summary>200 ms is the second check; timers are not exact.</summary>
    private static readonly TimeSpan HoldFor = TimeSpan.FromMilliseconds(180);

    private static readonly ushort[] CtrlKeys = [LeftCtrl, RightCtrl];

    /// <summary>Without the right Alt key: as AltGr it types letters on many keyboards.</summary>
    private static readonly ushort[] AltKeys = [LeftAlt];
    private static readonly ushort[] ShiftKeys = [LeftShift, RightShift];
    private static readonly ushort[] WinKeys = [LeftWin, RightWin];

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly Func<ushort, bool> _isReallyDown;
    private readonly ITimer _checks;
    private readonly HashSet<ushort> _down = [];
    private State _state = State.Idle;
    private long _pressedAt;
    private int _checksThatSaidUp;
    private TalkShortcut _shortcut;
    private bool _paused;

    public TalkKeyLogic(TimeProvider time)
        : this(time, _ => true)
    {
    }

    /// <param name="isReallyDown">What Windows says about a key now. A key-up can be missed, as when the lock screen takes over.</param>
    public TalkKeyLogic(TimeProvider time, Func<ushort, bool> isReallyDown)
    {
        (_time, _isReallyDown) = (time, isReallyDown);
        _checks = time.CreateTimer(_ => Check(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    private enum State
    {
        Idle,

        /// <summary>Both keys are down, for less than 200 ms.</summary>
        Pressed,
        Talking,

        /// <summary>It is another shortcut, or was cancelled. Nothing more happens until both keys are up.</summary>
        Spoilt,
    }

    public event Action<TalkKeyEvent>? Happened;

    public event Action? EscapePressed;

    public bool WatchEscape { get; set; }

    public TalkShortcut Shortcut
    {
        get => _shortcut;
        set
        {
            lock (_gate)
            {
                if (_shortcut != value)
                {
                    Spoil();
                    _shortcut = value;
                }
            }
        }
    }

    public bool Paused
    {
        get => _paused;
        set
        {
            lock (_gate)
            {
                if (value)
                {
                    Spoil();
                }

                _paused = value;
            }
        }
    }

    private ushort[] Second => _shortcut switch
    {
        TalkShortcut.CtrlShift => ShiftKeys,
        TalkShortcut.CtrlWin => WinKeys,
        _ => AltKeys,
    };

    private bool BothDown => _down.Overlaps(CtrlKeys) && _down.Overlaps(Second);

    private bool BothUp => !_down.Overlaps(CtrlKeys) && !_down.Overlaps(Second);

    public void Key(ushort virtualKey, bool down, bool extended, bool injected)
    {
        if (injected)
        {
            return;
        }

        lock (_gate)
        {
            var key = Exact(virtualKey, extended);
            if (down)
            {
                Down(key);
            }
            else
            {
                Up(key);
            }
        }
    }

    public void Dispose() => _checks.Dispose();

    /// <summary>Some keyboards only say Alt, and tell left from right by the extended mark.</summary>
    private static ushort Exact(ushort key, bool extended) => key switch
    {
        Shift => LeftShift,
        Ctrl or LeftCtrl => extended ? RightCtrl : LeftCtrl,
        Alt or LeftAlt => extended ? RightAlt : LeftAlt,
        _ => key,
    };

    private void Down(ushort key)
    {
        if (!_down.Add(key))
        {
            return;
        }

        if (key == Escape && WatchEscape && !_paused)
        {
            EscapePressed?.Invoke();
        }

        var ours = CtrlKeys.Contains(key) || Second.Contains(key);
        if (!ours)
        {
            Spoil();
        }
        else if (_state == State.Idle && BothDown)
        {
            // Key-ups can have been missed since. The key of this very moment is not in Windows' own list yet.
            _down.RemoveWhere(k => k != key && !_isReallyDown(k));
            if (BothDown)
            {
                Press();
            }
        }
    }

    private void Press()
    {
        _checksThatSaidUp = 0;
        _checks.Change(CheckEvery, CheckEvery);
        if (_paused || _down.Any(k => !CtrlKeys.Contains(k) && !Second.Contains(k)))
        {
            _state = State.Spoilt;
            return;
        }

        _state = State.Pressed;
        _pressedAt = _time.GetTimestamp();
        Happened?.Invoke(TalkKeyEvent.Pressed);
    }

    private void Up(ushort key)
    {
        _down.Remove(key);
        LetGo();
    }

    private void LetGo()
    {
        if (_state is State.Pressed or State.Talking && !BothDown)
        {
            End(_state == State.Talking ? TalkKeyEvent.Released : TalkKeyEvent.Cancelled, State.Idle);
        }
        else if (_state == State.Spoilt && BothUp)
        {
            End(null, State.Idle);
        }
    }

    private void Spoil()
    {
        if (_state is State.Pressed or State.Talking)
        {
            End(TalkKeyEvent.Cancelled, State.Spoilt);
        }
    }

    private void End(TalkKeyEvent? said, State next)
    {
        _state = next;
        if (next == State.Idle)
        {
            _checks.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        if (said is { } happened)
        {
            Happened?.Invoke(happened);
        }
    }

    /// <summary>Every 100 ms from the press until both keys are up.</summary>
    private void Check()
    {
        lock (_gate)
        {
            if (_state == State.Idle)
            {
                return;
            }

            var (ctrl, second) = (CtrlKeys.Any(_isReallyDown), Second.Any(_isReallyDown));
            var up = _state == State.Spoilt ? !ctrl && !second : !ctrl || !second;
            _checksThatSaidUp = up ? _checksThatSaidUp + 1 : 0;
            if (_checksThatSaidUp >= 2)
            {
                _down.RemoveWhere(k => !_isReallyDown(k));
                LetGo();
            }
            else if (!up && _state == State.Pressed && _time.GetElapsedTime(_pressedAt) >= HoldFor)
            {
                _state = State.Talking;
                Happened?.Invoke(TalkKeyEvent.Started);
            }
        }
    }
}
