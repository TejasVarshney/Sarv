using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;

namespace Sarv.Overlay;

/// <summary>What a drawing belongs to: a window, or the desktop of a monitor.</summary>
/// <param name="WindowId">Null for the desktop.</param>
/// <param name="Then">Where the window, or the monitor, was in the answer's picture.</param>
/// <param name="Monitor">The monitor in the picture, as it was then.</param>
internal sealed record Home(long? WindowId, RectD Then, MonitorInfo Monitor);

/// <summary>What the page follower knows about a drawing's spot.</summary>
/// <param name="Offset">How far the page moved within the window since the picture, in the picture's pixels.</param>
internal readonly record struct Follow(Pt Offset, FollowState State);

/// <summary>Where a drawing is now: every point is scaled and then shifted from where it was in the picture.</summary>
internal readonly record struct Placement(double Scale, Pt Shift, DrawnState State)
{
    public Pt Map(Pt p) => new((p.X * Scale) + Shift.X, (p.Y * Scale) + Shift.Y);

    public RectD Map(RectD r) => Map(new Pt(r.X, r.Y)) is var at ? new(at.X, at.Y, r.Width * Scale, r.Height * Scale) : default;

    public Pt Back(Pt p) => new((p.X - Shift.X) / Scale, (p.Y - Shift.Y) / Scale);

    public RectD Back(RectD r) => Back(new Pt(r.X, r.Y)) is var at ? new(at.X, at.Y, r.Width / Scale, r.Height / Scale) : default;

    public ScriptCommand Map(ScriptCommand command)
    {
        if (Scale == 1)
        {
            return command.Moved(Shift);
        }

        Func<Pt, Pt> map = Map;
        return command switch
        {
            Circle c => c with { Center = Map(c.Center), Rx = c.Rx * Scale, Ry = c.Ry * Scale },
            Box b => b with { Rect = Map(b.Rect) },
            Underline u => u with { From = Map(u.From), To = Map(u.To) },
            Polyline p => p with { Points = [.. p.Points.Select(map)] },
            WrittenText t => t with { At = Map(t.At) },
            PointedLabel l => l with { At = Map(l.At), To = l.To is { } to ? Map(to) : null },
            _ => command,
        };
    }
}

/// <summary>The rules for where a drawing is and how clear, when its window or page changes. It keeps nothing.</summary>
internal static class StageLogic
{
    public const double FaintOpacity = 0.25;
    private const double LeastVisible = 0.5;
    private const double VisibleAgain = 0.6;

    /// <param name="spot">What the drawing marks, in screen pixels of the picture.</param>
    public static Home HomeOf(ScreenPicture picture, RectD spot)
    {
        var centre = new Pt(spot.X + (spot.Width / 2), spot.Y + (spot.Height / 2));
        return picture.Windows.FirstOrDefault(w => !w.Minimised && w.Bounds.Contains(centre)) is { } window
            ? new(window.Id, window.Bounds, picture.Monitor)
            : new(null, picture.Monitor.Bounds, picture.Monitor);
    }

    /// <param name="follow">Null while the page is not followed. Then only the window counts.</param>
    /// <param name="before">Where the drawing was until now.</param>
    public static Placement Locate(
        Home home, RectD spot, IWindowTracker windows, IReadOnlyList<MonitorInfo> monitors, Follow? follow, Placement before)
    {
        RectD now;
        double scale;
        if (home.WindowId is { } id)
        {
            if (windows.Where(id) is not { } window)
            {
                return before with { State = DrawnState.WindowClosed };
            }

            if (window.Minimised)
            {
                return before with { State = DrawnState.WindowHidden };
            }

            now = window.Bounds;
            scale = MonitorOf(now, monitors)?.Scale ?? home.Monitor.Scale;
        }
        else if (monitors.FirstOrDefault(m => m.DeviceName == home.Monitor.DeviceName) is { } monitor)
        {
            (now, scale) = (monitor.Bounds, monitor.Scale);
        }
        else
        {
            return before with { State = DrawnState.WindowHidden };
        }

        var grown = scale / home.Monitor.Scale;
        var page = follow?.Offset ?? default;
        var place = new Placement(
            grown, new(now.X + ((page.X - home.Then.X) * grown), now.Y + ((page.Y - home.Then.Y) * grown)), DrawnState.Visible);
        var inWindow = place.Map(spot).Intersect(now);
        if (inWindow.Width <= 0 || follow?.State == FollowState.OffScreen)
        {
            return place with { State = DrawnState.ScrolledAway };
        }

        var visible = home.WindowId is { } own ? windows.VisibleShare(own, inWindow) : DesktopShare(windows, inWindow);
        if (visible < (before.State == DrawnState.WindowHidden ? VisibleAgain : LeastVisible))
        {
            return place with { State = DrawnState.WindowHidden };
        }

        return follow?.State == FollowState.Lost ? place with { State = DrawnState.Faint } : place;
    }

    public static double Opacity(DrawnState state) => state switch
    {
        DrawnState.Visible => 1,
        DrawnState.Faint => FaintOpacity,
        _ => 0,
    };

    /// <summary>The monitor that shows most of this area, or null when none shows any.</summary>
    public static MonitorInfo? MonitorOf(RectD area, IReadOnlyList<MonitorInfo> monitors)
    {
        double On(MonitorInfo m) => m.Bounds.Intersect(area) is var shared ? shared.Width * shared.Height : 0;
        return monitors.MaxBy(On) is { } most && On(most) > 0 ? most : null;
    }

    /// <summary>How much of an area on the desktop is not under any window, looked at in a grid of points.</summary>
    private static double DesktopShare(IWindowTracker windows, RectD area)
    {
        const int steps = 12;
        var above = windows.All().Where(w => !w.Minimised && w.Bounds.Intersect(area).Width > 0).ToList();
        if (above.Count == 0)
        {
            return 1;
        }

        var free = 0;
        for (var i = 0; i < steps * steps; i++)
        {
            var point = new Pt(area.X + (area.Width * ((i % steps) + 0.5) / steps), area.Y + (area.Height * ((i / steps) + 0.5) / steps));
            free += above.Exists(w => w.Bounds.Contains(point)) ? 0 : 1;
        }

        return (double)free / (steps * steps);
    }
}

/// <summary>A change of opacity over time. A new one begins where the last one has got to.</summary>
internal sealed class Fade
{
    private static readonly TimeSpan ToFaint = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan ToAnythingElse = TimeSpan.FromMilliseconds(120);

    private readonly double _from;
    private readonly double _to;
    private readonly TimeSpan _start;
    private readonly TimeSpan _length;

    private Fade(double from, double to, TimeSpan start, TimeSpan length) => (_from, _to, _start, _length) = (from, to, start, length);

    public static Fade At(double opacity) => new(opacity, opacity, default, default);

    public Fade To(DrawnState state, TimeSpan now)
    {
        var target = StageLogic.Opacity(state);
        return target == _to ? this : new(Opacity(now), target, now, state == DrawnState.Faint ? ToFaint : ToAnythingElse);
    }

    public bool IsRunning(TimeSpan now) => now < _start + _length;

    public double Opacity(TimeSpan now)
    {
        if (!IsRunning(now))
        {
            return _to;
        }

        var left = 1 - Math.Max(0, (now - _start) / _length);
        return _to + ((_from - _to) * left * left);
    }
}
