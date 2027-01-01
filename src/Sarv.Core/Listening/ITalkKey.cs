namespace Sarv.Core.Listening;

public enum TalkKeyEvent
{
    /// <summary>The keys went down. Show nothing yet, but get things ready.</summary>
    Pressed,

    /// <summary>Held long enough: the student is talking.</summary>
    Started,

    /// <summary>Let go after <see cref="Started"/>.</summary>
    Released,

    /// <summary>Another key was pressed, or the keys were let go before <see cref="Started"/>.</summary>
    Cancelled,

    /// <summary>A single tap of the Copilot key.</summary>
    Tapped,
}

public enum TalkShortcut
{
    CtrlAlt,
    CtrlShift,
    CtrlWin,
}

/// <summary>Watches for the keys the student holds to talk. The only key it ever keeps from the student's app is an Esc, see <see cref="KeepsEscape"/>.</summary>
public interface ITalkKey : IDisposable
{
    /// <summary>Never raised on the thread that watches the keyboard.</summary>
    event Action<TalkKeyEvent>? Happened;

    /// <summary>
    /// Raised only while <see cref="WatchEscape"/> is true, and not for a press that is left alone, see
    /// <see cref="LeavesEscape"/>. Says what <see cref="KeepsEscape"/> said to this press.
    /// </summary>
    event Action<bool>? EscapePressed;

    bool WatchEscape { get; set; }

    /// <summary>
    /// Asked at a press of Esc that will be raised. True keeps it, and its release, from the app that has the keyboard.
    /// Every program waits for its keys until it has answered, so it must be quick.
    /// </summary>
    Func<bool>? KeepsEscape { get; set; }

    /// <summary>
    /// Asked before <see cref="KeepsEscape"/>, and as quick. True when this press only takes back a word that is still being
    /// put together. It goes on to the keyboard of that language then, and nobody here hears of it.
    /// </summary>
    Func<bool>? LeavesEscape { get; set; }

    TalkShortcut Shortcut { get; set; }

    bool Paused { get; set; }
}
