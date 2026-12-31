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
}
