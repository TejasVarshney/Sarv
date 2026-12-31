using Sarv.Core.Geometry;

namespace Sarv.Core.Script;

public static class ScriptPlacement
{
    private const int MostTimesLarger = 2;

    /// <summary>
    /// Moves a screen command from pixels of the picture the AI saw to pixels of the real screen, which is what a
    /// scene holds. Other commands are returned as they are. Null for a shape that lies outside the picture or is far
    /// larger than it: moved to the edge, it would mark the wrong thing.
    /// </summary>
    public static ScriptCommand? ToScreen(this PixelMap map, ScriptCommand command)
    {
        if (!IsInPicture())
        {
            return null;
        }

        var (wider, taller) = (map.Monitor.Width / map.ImageWidth, map.Monitor.Height / map.ImageHeight);
        return command switch
        {
            Circle c => c with { Center = map.ToScreen(c.Center), Rx = c.Rx * wider, Ry = c.Ry * taller },
            Box b => b with { Rect = Move(b.Rect) },
            Underline u => u with { From = map.ToScreen(u.From), To = map.ToScreen(u.To) },
            Polyline p => p with { Points = [.. p.Points.Select(map.ToScreen)] },
            WrittenText t => t with { At = map.ToScreen(t.At) },
            PointedLabel l => l with { At = map.ToScreen(l.At), To = l.To is { } to ? map.ToScreen(to) : null },
            _ => command,
        };

        bool IsInPicture() => command switch
        {
            Circle c => c.Rx <= map.ImageWidth * MostTimesLarger && c.Ry <= map.ImageHeight * MostTimesLarger
                && Touches(c.Center.X - c.Rx, c.Center.Y - c.Ry, c.Center.X + c.Rx, c.Center.Y + c.Ry),
            Box b => Touches(b.Rect.X, b.Rect.Y, b.Rect.Right, b.Rect.Bottom),
            Underline u => TouchesAny([u.From, u.To]),
            Polyline p => TouchesAny(p.Points),
            _ => true,
        };

        bool TouchesAny(IReadOnlyList<Pt> points) =>
            Touches(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));

        bool Touches(double left, double top, double right, double bottom) =>
            right > 0 && bottom > 0 && left < map.ImageWidth && top < map.ImageHeight;

        RectD Move(RectD r)
        {
            var (from, to) = (map.ToScreen(new(r.X, r.Y)), map.ToScreen(new(r.Right, r.Bottom)));
            return new(from.X, from.Y, to.X - from.X, to.Y - from.Y);
        }
    }

    /// <summary>The reverse of <see cref="ToScreen"/>, for telling the AI what is drawn already.</summary>
    public static ScriptCommand ToPicture(this PixelMap map, ScriptCommand onScreen)
    {
        var (across, down) = (map.ImageWidth / map.Monitor.Width, map.ImageHeight / map.Monitor.Height);
        return Change(
            onScreen,
            p => map.ToImage(p) is var at ? new(Short(at.X), Short(at.Y)) : default,
            size => new(Short(size.X * across), Short(size.Y * down)));

        // Long fractions would only cost the AI time.
        static double Short(double pixels) => Math.Round(pixels, 2);
    }

    /// <summary>The same screen command somewhere else.</summary>
    public static ScriptCommand Moved(this ScriptCommand command, Pt by) =>
        Change(command, p => new(p.X + by.X, p.Y + by.Y), size => size);

    /// <summary>The area a screen command covers, without its texts, or null for a command that has no place.</summary>
    public static RectD? Area(this ScriptCommand command) => command switch
    {
        Circle c => new(c.Center.X - c.Rx, c.Center.Y - c.Ry, c.Rx * 2, c.Ry * 2),
        Box b => b.Rect,
        Underline u => Around([u.From, u.To]),
        Polyline p => Around(p.Points),
        WrittenText t => Around([t.At]),
        PointedLabel l => Around(l.To is { } to ? [l.At, to] : [l.At]),
        _ => null,
    };

    /// <summary>Whether the middle of a screen command is on this monitor.</summary>
    internal static bool IsOn(this ScriptCommand command, MonitorInfo monitor) =>
        command.Area() is { } area && monitor.Bounds.Contains(new(area.X + (area.Width / 2), area.Y + (area.Height / 2)));

    private static RectD Around(IReadOnlyList<Pt> points)
    {
        var (left, top) = (points.Min(p => p.X), points.Min(p => p.Y));
        return new(left, top, points.Max(p => p.X) - left, points.Max(p => p.Y) - top);
    }

    private static ScriptCommand Change(ScriptCommand command, Func<Pt, Pt> place, Func<Pt, Pt> size)
    {
        return command switch
        {
            Circle c => size(new(c.Rx, c.Ry)) is var radii ? c with { Center = place(c.Center), Rx = radii.X, Ry = radii.Y } : c,
            Box b => b with { Rect = Rect(b.Rect) },
            Underline u => u with { From = place(u.From), To = place(u.To) },
            Polyline p => p with { Points = [.. p.Points.Select(place)] },
            WrittenText t => t with { At = place(t.At) },
            PointedLabel l => l with { At = place(l.At), To = l.To is { } to ? place(to) : null },
            _ => command,
        };

        RectD Rect(RectD r)
        {
            var (corner, extent) = (place(new(r.X, r.Y)), size(new(r.Width, r.Height)));
            return new(corner.X, corner.Y, extent.X, extent.Y);
        }
    }
}
