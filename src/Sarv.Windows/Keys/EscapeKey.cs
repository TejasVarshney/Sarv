using System.Diagnostics;

namespace Sarv.Windows.Keys;

/// <summary>
/// Decides about Esc while Windows waits: whether it is for us, and whether it must not go on to the program that has the
/// keyboard. Only the thread that watches the keyboard tells it about the key.
/// </summary>
/// <param name="isReallyDown">What Windows says about a key now.</param>
internal sealed class EscapeKey(TimeProvider time, Func<ushort, bool> isReallyDown)
{
    public const ushort Code = 0x1B;

    /// <summary>A held key comes again after a second at the latest. Later than this, its release was missed.</summary>
    private static readonly TimeSpan LongestRepeat = TimeSpan.FromSeconds(1.5);

    /// <summary>With these it is another shortcut, such as the one for the Task Manager.</summary>
    private static readonly ushort[] Others = [0x11, 0x12, 0x5B, 0x5C];

    private long? _downAt;
    private bool _isKept;

    /// <summary>Raised once for each press that is not left alone, however long it is held. Says whether it is kept.</summary>
    public event Action<bool>? Pressed;

    public bool IsWatched { get; set; }

    public bool Paused { get; set; }

    /// <inheritdoc cref="Core.Listening.ITalkKey.KeepsEscape"/>
    public Func<bool>? Keeps { get; set; }

    /// <inheritdoc cref="Core.Listening.ITalkKey.LeavesEscape"/>
    public Func<bool>? Leaves { get; set; }

    /// <returns>Whether Windows is to pass it on to nobody.</returns>
    public bool Change(bool down)
    {
        var isHeld = _downAt is { } at && time.GetElapsedTime(at) < LongestRepeat;
        if (!down)
        {
            var wasKept = _isKept;
            (_downAt, _isKept) = (null, false);
            return wasKept;
        }

        _downAt = time.GetTimestamp();
        if (!isHeld)
        {
            var isForUs = IsWatched && !Paused && !Says(Leaves);
            _isKept = isForUs && !Others.Any(isReallyDown) && Says(Keeps);
            if (isForUs)
            {
                Pressed?.Invoke(_isKept);
            }
        }

        return _isKept;
    }

    /// <summary>A fault here would end the whole program, because Windows is the one who calls.</summary>
    private static bool Says(Func<bool>? who)
    {
        try
        {
            return who?.Invoke() ?? false;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"Nobody could say whose Esc it is: {e}");
            return false;
        }
    }
}
