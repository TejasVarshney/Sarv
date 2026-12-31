using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Ink;

/// <summary>Finds a place for the text of a drawing: beside it, on the screen, and clear of what is there already.</summary>
public static class LabelPlacer
{
    private const double Gap = 6;
    private const double MostCovered = 0.2;

    /// <param name="size">The size of the text.</param>
    /// <param name="monitor">The screen, in the same pixels as the shape.</param>
    /// <param name="taken">The bounds of other drawings and labels.</param>
    /// <param name="scale">The monitor's scaling.</param>
    public static RectD Place(ScriptCommand shape, Vector2 size, RectD monitor, IReadOnlyList<RectD> taken, double scale = 1)
    {
        double Covered(RectD place) => taken.Sum(t => place.Intersect(t) is var shared ? shared.Width * shared.Height : 0);

        RectD beside;
        RectD? chosen = null;
        switch (shape)
        {
            case WrittenText t:
                return Onto(monitor, At(t.At));
            case PointedLabel l:
                beside = At(l.At);
                chosen = Onto(monitor, beside);
                if (chosen == beside && Covered(beside) <= size.X * size.Y * MostCovered)
                {
                    return beside;
                }

                break;
            case Polyline { Kind: PolylineKind.Arrow } arrow:
                // An arrow is named where it begins, and its own line must stay readable.
                beside = new(arrow.Points[0].X, arrow.Points[0].Y, 0, 0);
                taken = [.. taken, .. Along(arrow.Points, 3 * scale)];
                break;
            default:
                beside = shape.Area() ?? default;
                break;
        }

        var places = Beside(beside, size, Gap * scale).ToList();
        foreach (var place in places)
        {
            if (Onto(monitor, place) == place && Covered(place) == 0)
            {
                return place;
            }
        }

        return (chosen is { } own ? [own, .. places] : places).Select(p => Onto(monitor, p)).MinBy(Covered);

        RectD At(Pt corner) => new(corner.X, corner.Y, size.X, size.Y);
    }

    private static IEnumerable<RectD> Beside(RectD shape, Vector2 size, double gap)
    {
        var (middleX, middleY) = (shape.X + ((shape.Width - size.X) / 2), shape.Y + ((shape.Height - size.Y) / 2));
        for (var times = 1; times <= 3; times++)
        {
            var away = gap * times;
            yield return new(middleX, shape.Y - away - size.Y, size.X, size.Y);
            yield return new(middleX, shape.Bottom + away, size.X, size.Y);
            yield return new(shape.Right + away, middleY, size.X, size.Y);
            yield return new(shape.X - away - size.X, middleY, size.X, size.Y);
        }
    }

    /// <summary>A text larger than the monitor starts at its top left corner.</summary>
    internal static RectD Onto(RectD monitor, RectD place) => place with
    {
        X = Math.Max(monitor.X, Math.Min(place.X, monitor.Right - place.Width)),
        Y = Math.Max(monitor.Y, Math.Min(place.Y, monitor.Bottom - place.Height)),
    };

    private static IEnumerable<RectD> Along(IReadOnlyList<Pt> points, double reach)
    {
        const int steps = 40;
        for (var i = 1; i < points.Count; i++)
        {
            var (a, b) = (points[i - 1], points[i]);
            for (var s = 0; s <= steps; s++)
            {
                yield return new RectD(a.X + ((b.X - a.X) * s / steps), a.Y + ((b.Y - a.Y) * s / steps), 0, 0).Inflate(reach);
            }
        }
    }
}
