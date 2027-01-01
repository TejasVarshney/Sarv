using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarv.Core.Listening;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Windows.Keys;

/// <summary>
/// Watches the keyboard for the talk key. Windows waits for the watching thread at every key the student presses, so
/// that thread only writes the key down and passes it on. It keeps nothing but an Esc that <see cref="KeepsEscape"/> wants.
/// </summary>
public sealed class TalkKey : ITalkKey
{
    private readonly BlockingCollection<KeyChange> _keys = [];
    private readonly BlockingCollection<Action> _events = [];
    private readonly TalkKeyLogic _logic;
    private readonly EscapeKey _escape;
    private readonly long[] _times = new long[4096];

    /// <summary>Windows calls it for as long as the keyboard is watched, so it must not be collected.</summary>
    private readonly HOOKPROC _onKey;
    private uint _watchingThread;
    private int _timed;
    private int _disposed;

    public TalkKey()
        : this(TimeProvider.System, watchKeyboard: true, key => PInvoke.GetAsyncKeyState(key) < 0)
    {
    }

    internal TalkKey(TimeProvider time, bool watchKeyboard, Func<ushort, bool> isReallyDown)
    {
        _onKey = OnKey;
        _logic = new TalkKeyLogic(time, isReallyDown);
        _logic.Happened += e => Raise(() => Happened?.Invoke(e));
        _escape = new(time, isReallyDown);
        _escape.Pressed += isKept => Raise(() => EscapePressed?.Invoke(isKept));
        if (watchKeyboard)
        {
            var watching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            new Thread(() => Watch(watching)) { IsBackground = true, Name = "Sarv keyboard", Priority = ThreadPriority.Highest }.Start();
            watching.Task.GetAwaiter().GetResult();
        }

        new Thread(() => Work(_keys, k => _logic.Key(k.Key, k.Down, k.Extended, k.Injected))) { IsBackground = true, Name = "Sarv keys" }.Start();
        new Thread(() => Work(_events, raise => raise())) { IsBackground = true, Name = "Sarv key events" }.Start();
    }

    public event Action<TalkKeyEvent>? Happened;

    public event Action<bool>? EscapePressed;

    public bool WatchEscape
    {
        get => _escape.IsWatched;
        set => _escape.IsWatched = value;
    }

    public Func<bool>? KeepsEscape
    {
        get => _escape.Keeps;
        set => _escape.Keeps = value;
    }

    public Func<bool>? LeavesEscape
    {
        get => _escape.Leaves;
        set => _escape.Leaves = value;
    }

    public TalkShortcut Shortcut
    {
        get => _logic.Shortcut;
        set => _logic.Shortcut = value;
    }

    public bool Paused
    {
        get => _logic.Paused;
        set => _logic.Paused = _escape.Paused = value;
    }

    /// <summary>How long Windows had to wait for us at each of the latest keys, for reports.</summary>
    public IReadOnlyList<TimeSpan> Delays =>
        [.. _times.Take(Math.Min(Volatile.Read(ref _timed), _times.Length)).Select(t => new TimeSpan(t))];

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_watchingThread != 0)
        {
            PInvoke.PostThreadMessage(_watchingThread, PInvoke.WM_QUIT, default, default);
        }

        _logic.Dispose();
        _keys.CompleteAdding();
        _events.CompleteAdding();
    }

    /// <summary>What the hook does with a key. Tests and measurements call it in place of a keyboard.</summary>
    /// <returns>Whether the key is kept from everybody else.</returns>
    internal bool Feed(ushort key, bool down, bool extended, bool injected)
    {
        var from = Stopwatch.GetTimestamp();
        var isKept = key == EscapeKey.Code && !injected && _escape.Change(down);
        Add(_keys, new(key, down, extended, injected));
        _times[_timed % _times.Length] = Stopwatch.GetElapsedTime(from).Ticks;
        _timed++;
        return isKept;
    }

    private static void Add<T>(BlockingCollection<T> to, T item)
    {
        try
        {
            to.Add(item);
        }
        catch (InvalidOperationException)
        {
            // Disposed a moment ago.
        }
    }

    private static void Work<T>(BlockingCollection<T> items, Action<T> handle)
    {
        foreach (var item in items.GetConsumingEnumerable())
        {
            handle(item);
        }
    }

    private void Raise(Action raise) => Add(_events, raise);

    private void Watch(TaskCompletionSource watching)
    {
        // This makes Windows create the thread's message queue, so that the message to stop always arrives.
        PInvoke.PeekMessage(out _, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        _watchingThread = PInvoke.GetCurrentThreadId();
        using var hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _onKey, PInvoke.GetModuleHandle((string?)null), 0);
        if (hook.IsInvalid)
        {
            watching.SetException(new Win32Exception(Marshal.GetLastPInvokeError(), "Windows does not let the talk key be watched."));
            return;
        }

        watching.SetResult();
        while (PInvoke.GetMessage(out _, default, 0, 0) > 0)
        {
        }
    }

    private unsafe LRESULT OnKey(int code, WPARAM message, LPARAM about)
    {
        if (code >= 0)
        {
            var key = (KBDLLHOOKSTRUCT*)about.Value;
            var isKept = Feed(
                (ushort)key->vkCode,
                down: (key->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_UP) == 0,
                extended: (key->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_EXTENDED) != 0,
                injected: (key->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) != 0);
            if (isKept)
            {
                return new LRESULT(1);
            }
        }

        return PInvoke.CallNextHookEx(null, code, message, about);
    }

    private readonly record struct KeyChange(ushort Key, bool Down, bool Extended, bool Injected);
}
