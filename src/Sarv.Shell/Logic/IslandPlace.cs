using Sarv.Core.Geometry;

namespace Sarv.Shell.Logic;

/// <summary>The island's visible shape, in units of 1/96 inch. It is centred, so it needs no side.</summary>
/// <param name="Top">From the top edge of the monitor.</param>
internal readonly record struct Pill(double Width, double Height, double Top)
{
    public const double LargestCorner = 20;

    /// <summary>Round ends for one line; gentler corners when there is more in it.</summary>
    public double Corner => Math.Min(Height / 2, LargestCorner);
}

/// <summary>
/// Where the island is on a monitor. Its window always has the same size, and Windows cuts it down to the pill, so
/// that everything beside the pill can be clicked.
/// </summary>
internal sealed class IslandPlace(RectD monitor, double scale)
{
    public const double FromTop = 12;
    private const double WidestEver = 560;
    private const double BesidePill = 8;
    private const double WindowHeight = 320;

    /// <summary>On each side. The blackboard has its close button in the corner: 44 wide, 14 from the edge.</summary>
    private const double LeavesFree = 66;

    public double Scale => scale;

    /// <summary>The widest pill on this monitor, in units of 1/96 inch.</summary>
    public double Widest => Math.Min(WidestEver, (monitor.Width / scale) - (2 * LeavesFree));

    /// <summary>In screen pixels.</summary>
    public RectD Window
    {
        get
        {
            var width = Math.Min(monitor.Width, Math.Round((Widest + (2 * BesidePill)) * scale));
            var height = Math.Min(monitor.Height, Math.Round(WindowHeight * scale));
            return new(monitor.X + Math.Floor((monitor.Width - width) / 2), monitor.Y, width, height);
        }
    }

    /// <summary>The pill in pixels of the window.</summary>
    public RectD InWindow(Pill pill)
    {
        var width = pill.Width * scale;
        return new((Window.Width - width) / 2, pill.Top * scale, width, pill.Height * scale);
    }

    /// <summary>
    /// What Windows leaves of the window, in whole pixels of it. Windows cuts without soft edges, so the cut runs one
    /// pixel outside the pill, whose own edge is soft.
    /// </summary>
    public RectD Cut(Pill pill)
    {
        var exact = InWindow(pill);
        var (left, top) = (Math.Max(0, Math.Floor(exact.X) - 1), Math.Max(0, Math.Floor(exact.Y) - 1));
        var right = Math.Min(Window.Width, Math.Ceiling(exact.Right) + 1);
        return new(left, top, right - left, Math.Ceiling(exact.Bottom) + 1 - top);
    }
}
