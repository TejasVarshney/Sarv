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

/// <summary>Watches for the keys the student holds to talk. It never keeps a key from the student's app.</summary>
public interface ITalkKey : IDisposable
{
    /// <summary>Never raised on the thread that watches the keyboard.</summary>
    event Action<TalkKeyEvent>? Happened;

    /// <summary>Raised only while <see cref="WatchEscape"/> is true.</summary>
    event Action? EscapePressed;

    bool WatchEscape { get; set; }

    TalkShortcut Shortcut { get; set; }

    bool Paused { get; set; }
}
