namespace Sarv.Windows;

public enum FrameStatus
{
    Ok,

    /// <summary>Nothing on the screen changed since the last frame.</summary>
    NoChange,

    /// <summary>Windows cut the source off, for example after sleep or a display change. Open a new one.</summary>
    AccessLost,
}

/// <summary>Supplies pictures of one monitor.</summary>
public interface IFrameSource : IDisposable
{
    /// <summary>Waits up to <paramref name="timeout"/> for a changed picture. The frame is set only for <see cref="FrameStatus.Ok"/>.</summary>
    FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame);

    /// <summary>
    /// Gives the memory of a picture back, for the next ones. Call it only when nobody holds the picture any more: its
    /// pixels change from then on. Pictures that are not given back never change.
    /// </summary>
    void Recycle(CapturedFrame frame)
    {
    }
}

/// <summary>Something on the screen that can be left out of captures, such as the overlay.</summary>
public interface ICaptureExcludable
{
    void SetExcludedFromCapture(bool excluded);
}
