using Sarv.Core.Geometry;

namespace Sarv.Core.Script;

public static class ScriptPlacement
{
    /// <summary>
    /// Moves a screen command from pixels of the picture the AI saw to pixels of the real screen, which is what a
    /// scene holds. Other commands are returned as they are.
    /// </summary>
    public static ScriptCommand ToScreen(this PixelMap map, ScriptCommand command)
    {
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

        RectD Move(RectD r)
        {
            var (from, to) = (map.ToScreen(new(r.X, r.Y)), map.ToScreen(new(r.Right, r.Bottom)));
            return new(from.X, from.Y, to.X - from.X, to.Y - from.Y);
        }
    }
}
