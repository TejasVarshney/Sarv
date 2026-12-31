using Sarv.Core.Geometry;

namespace Sarv.Ink;

/// <summary>
/// How a hand moves the pen along one stroke. It starts and ends slowly and slows down in bends, and the line gets
/// thinner where the pen is fast.
/// </summary>
internal sealed class PenMotion
{
    /// <summary>A bend at least this wide does not slow the hand down.</summary>
    private const double EasyBend = 120;
    private const double SlowestInBend = 0.35;
    private const double SlowestAtEnd = 0.3;
    private const double GettingUpToSpeed = 110;
    private const double Thickest = 1.13;
    private const double Thinnest = 0.78;
    private const double MostWidthChange = 1.045;

    private readonly double[] _times;
    private readonly double _spacing;

    private PenMotion(Pt[] points, double[] widths, double[] times, double length, bool isMarker)
    {
        (Points, Widths, _times, Length, IsMarker) = (points, widths, times, length, isMarker);
        _spacing = length / (points.Length - 1);
    }

    /// <summary>Evenly spaced.</summary>
    public IReadOnlyList<Pt> Points { get; }

    /// <summary>How wide the line is at each point.</summary>
    public IReadOnlyList<double> Widths { get; }

    public double Length { get; }

    /// <summary>A marker has straight ends and does not change its width.</summary>
    public bool IsMarker { get; }

    /// <summary>In seconds.</summary>
    public double Duration => _times[^1];

    public static PenMotion Of(Stroke stroke, double scale)
    {
        // A fine pen draws small things, and the board shows them three times as large. No corners must be seen then.
        var points = Evenly(stroke, Math.Clamp((int)Math.Ceiling(stroke.Length / (5 * Math.Min(1, scale))), 12, 600));
        var spacing = stroke.Length / (points.Length - 1);
        var speeds = Speeds(points, spacing, scale);
        var times = new double[points.Length];
        for (var i = 1; i < times.Length; i++)
        {
            times[i] = times[i - 1] + (2 / (speeds[i - 1] + speeds[i]));
        }

        var stretch = (0.12 + (stroke.Length / (1100 * scale))) / times[^1];
        for (var i = 1; i < times.Length; i++)
        {
            times[i] *= stretch;
        }

        return new(points, stroke.IsMarker ? [.. speeds.Select(_ => stroke.Width)] : WidthsFor(speeds, stroke.Width), times, stroke.Length, stroke.IsMarker);
    }

    /// <summary>The same movement, faster.</summary>
    public PenMotion InTime(double share) => new([.. Points], [.. Widths], [.. _times.Select(t => t * share)], Length, IsMarker);

    /// <summary>How far along the stroke the pen is.</summary>
    public double LengthAt(double seconds)
    {
        if (seconds <= 0 || seconds >= Duration)
        {
            return seconds <= 0 ? 0 : Length;
        }

        var next = Array.BinarySearch(_times, seconds);
        next = next < 0 ? ~next : next;
        return next == 0 ? 0 : (next - 1 + ((seconds - _times[next - 1]) / (_times[next] - _times[next - 1]))) * _spacing;
    }

    /// <summary>The points and widths up to this length. The last one lies between two of the stroke's own.</summary>
    public (Pt At, double Width)[] UpTo(double length)
    {
        var steps = _spacing > 0 ? Math.Clamp(length / _spacing, 0, Points.Count - 1) : Points.Count - 1;
        var whole = (int)steps;
        var part = steps - whole;
        var result = new (Pt, double)[whole + (part > 0 ? 2 : 1)];
        for (var i = 0; i <= whole; i++)
        {
            result[i] = (Points[i], Widths[i]);
        }

        if (part > 0)
        {
            var (a, b) = (Points[whole], Points[whole + 1]);
            result[^1] = (new(a.X + ((b.X - a.X) * part), a.Y + ((b.Y - a.Y) * part)), Widths[whole] + ((Widths[whole + 1] - Widths[whole]) * part));
        }

        return result;
    }

    private static Pt[] Evenly(Stroke stroke, int count)
    {
        var points = new Pt[count + 1];
        var (corner, before) = (1, 0.0);
        for (var i = 0; i <= count; i++)
        {
            var wanted = stroke.Length * i / count;
            var length = Stroke.Distance(stroke.Points[corner - 1], stroke.Points[corner]);
            while (before + length < wanted && corner < stroke.Points.Count - 1)
            {
                before += length;
                corner++;
                length = Stroke.Distance(stroke.Points[corner - 1], stroke.Points[corner]);
            }

            var share = length > 0 ? Math.Min(1, (wanted - before) / length) : 0;
            var (a, b) = (stroke.Points[corner - 1], stroke.Points[corner]);
            points[i] = new(a.X + ((b.X - a.X) * share), a.Y + ((b.Y - a.Y) * share));
        }

        points[^1] = stroke.Points[^1];
        return points;
    }

    /// <summary>From 0 to 1 at each point. Hands draw bends at about the cube root of their radius.</summary>
    private static double[] Speeds(Pt[] points, double spacing, double scale)
    {
        const int reach = 2;
        var speeds = new double[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var (from, to) = (Math.Max(0, i - reach), Math.Min(points.Length - 1, i + reach));
            var turned = 0.0;
            for (var at = from + 1; at < to; at++)
            {
                turned += Math.Abs(Turn(points[at - 1], points[at], points[at + 1]));
            }

            var radius = turned > 0 ? spacing * (to - from) / turned : double.PositiveInfinity;
            speeds[i] = Math.Clamp(Math.Cbrt(radius / (EasyBend * scale)), SlowestInBend, 1);
        }

        var length = spacing * (points.Length - 1);
        var ramp = Math.Min(length * 0.25, GettingUpToSpeed * scale);
        for (var i = 0; i < points.Length; i++)
        {
            var share = ramp > 0 ? Math.Min(1, Math.Min(i * spacing, length - (i * spacing)) / ramp) : 1;
            speeds[i] *= SlowestAtEnd + ((1 - SlowestAtEnd) * share * share * (3 - (2 * share)));
        }

        return speeds;
    }

    internal static double Turn(Pt a, Pt b, Pt c)
    {
        var (x1, y1, x2, y2) = (b.X - a.X, b.Y - a.Y, c.X - b.X, c.Y - b.Y);
        return Math.Atan2((x1 * y2) - (y1 * x2), (x1 * x2) + (y1 * y2));
    }

    private static double[] WidthsFor(double[] speeds, double normal)
    {
        var (slowest, fastest) = (speeds.Min(), speeds.Max());
        var widths = new double[speeds.Length];
        for (var i = 0; i < widths.Length; i++)
        {
            var share = fastest > slowest ? (speeds[i] - slowest) / (fastest - slowest) : 0.5;
            widths[i] = normal * (Thickest + ((Thinnest - Thickest) * share));
        }

        // Ink has no steps.
        for (var i = 1; i < widths.Length; i++)
        {
            widths[i] = Math.Min(widths[i], widths[i - 1] * MostWidthChange);
        }

        for (var i = widths.Length - 2; i >= 0; i--)
        {
            widths[i] = Math.Min(widths[i], widths[i + 1] * MostWidthChange);
        }

        return widths;
    }
}
