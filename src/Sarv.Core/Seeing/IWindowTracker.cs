using Sarv.Core.Geometry;

namespace Sarv.Core.Seeing;

/// <param name="Minimised">Also true on another virtual desktop.</param>
public sealed record WindowPlace(long Id, RectD Bounds, bool Minimised);

/// <summary>Knows where the student's windows are. Our own windows never count, except in <see cref="Ours"/>.</summary>
public interface IWindowTracker : IDisposable
{
    /// <summary>A window moved, opened, closed or changed order. At most once in 8 ms.</summary>
    event Action? Changed;

    /// <summary>Every window as it is now, topmost first.</summary>
    IReadOnlyList<WindowPlace> All();

    /// <summary>The topmost window at this point, or null for the desktop.</summary>
    long? WindowAt(Pt point);

    /// <summary>Null when the window is closed.</summary>
    WindowPlace? Where(long windowId);

    /// <summary>How much of the area this window shows, from 0 to 1, without the parts other windows cover.</summary>
    double VisibleShare(long windowId, RectD area);

    /// <summary>
    /// What our own windows cover now, in screen pixels: the island, the settings and the buttons, but not the drawings,
    /// which cover nothing. A picture of the screen can show them on top of the student's page. <see cref="Changed"/>
    /// does not tell when they move.
    /// </summary>
    IReadOnlyList<RectD> Ours();
}
