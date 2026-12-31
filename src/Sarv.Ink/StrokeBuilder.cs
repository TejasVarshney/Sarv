using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Ink;

/// <summary>Turns a drawing command into pen strokes with the small irregularities of a hand.</summary>
public static class StrokeBuilder
{
    internal const double PenWidth = 5;
    internal const double TextSize = 30;
    private const double MarkerWidth = 40;

    /// <summary>The same seed always gives the same strokes, so a drawing does not shimmer when redrawn.</summary>
    public static IReadOnlyList<Stroke> Build(ScriptCommand command, int seed)
    {
        var hand = new Random(seed);
        return command switch
        {
            Circle c => [Stroke.Through(Oval(c, hand), PenWidth)],
            Box { Filled: true } b => Marker(b.Rect),
            Box b => [Stroke.Through(Outline(b.Rect, hand), PenWidth)],
            Underline u => [Stroke.Through(Line(u.From, u.To, hand), PenWidth)],
            Polyline { Kind: PolylineKind.Arrow } a => Arrow(a, hand),
            Polyline p => [Stroke.Through(Joined(p.Closed ? [.. p.Points, p.Points[0]] : p.Points, hand), PenWidth)],
            PointedLabel { To: { } to } l => LabelLine(l, to, hand),
            _ => [],
        };
    }

    private static List<Pt> Oval(Circle c, Random hand)
    {
        const double overlap = 0.25;
        var around = Math.PI * (c.Rx + c.Ry);
        var count = (int)Math.Clamp(around / 6, 24, 400);
        var start = -1.8 + (hand.NextDouble() * 0.4);
        var (wave1, wave2) = (hand.NextDouble() * Math.Tau, hand.NextDouble() * Math.Tau);
        var points = new List<Pt>(count + 1);
        for (var i = 0; i <= count; i++)
        {
            var share = (double)i / count;
            var angle = start + (share * (Math.Tau + overlap));

            // The largest possible error is 4.5%, and the ends miss each other slightly, as they do by hand.
            var size = 1 + (0.02 * Math.Sin(angle + wave1)) + (0.01 * Math.Sin((2 * angle) + wave2)) + (0.03 * (share - 0.5));
            points.Add(new(c.Center.X + (c.Rx * size * Math.Cos(angle)), c.Center.Y + (c.Ry * size * Math.Sin(angle))));
        }

        return points;
    }

    private static List<Stroke> Marker(RectD box)
    {
        var rows = (int)Math.Ceiling(box.Height / MarkerWidth);
        var width = box.Height / rows;
        var strokes = new List<Stroke>(rows);
        for (var row = 0; row < rows; row++)
        {
            var y = box.Y + ((row + 0.5) * width);
            strokes.Add(Stroke.Through([new(box.X, y), new(box.Right, y)], width));
        }

        return strokes;
    }

    private static List<Pt> Outline(RectD box, Random hand)
    {
        double Slip() => (hand.NextDouble() - 0.5) * 3;
        var start = new Pt(box.X + Slip(), box.Y + Slip());
        return Joined(
            [start, new(box.Right + Slip(), box.Y + Slip()), new(box.Right + Slip(), box.Bottom + Slip()), new(box.X + Slip(), box.Bottom + Slip()), start],
            hand);
    }

    private static List<Stroke> Arrow(Polyline arrow, Random hand)
    {
        var points = arrow.Points;
        var shaft = Stroke.Through(points.Count == 2 ? Line(points[0], points[1], hand) : Curve(points), PenWidth);
        var tip = points[^1];
        var before = points.LastOrDefault(p => p != tip, new(tip.X - 1, tip.Y));
        var back = Math.Atan2(before.Y - tip.Y, before.X - tip.X);
        var size = Math.Clamp(shaft.Length * 0.2, 14, 32);
        Pt Barb(double turn) => new(tip.X + (size * Math.Cos(back + turn)), tip.Y + (size * Math.Sin(back + turn)));
        return [shaft, Stroke.Through([Barb(0.5), tip, Barb(-0.45)], PenWidth)];
    }

    private static List<Stroke> LabelLine(PointedLabel label, Pt to, Random hand)
    {
        // The exact size of the text is known only when it is laid out; this is close enough to start beside it.
        var text = new RectD(label.At.X, label.At.Y, TextReveal.Units(label.Text).Count * TextSize * 0.6, TextSize * 1.4).Inflate(6);
        var from = new Pt(Math.Clamp(to.X, text.X, text.Right), Math.Clamp(to.Y, text.Y, text.Bottom));
        return from == to ? [] : [Stroke.Through(Line(from, to, hand), PenWidth * 0.7)];
    }

    private static List<Pt> Joined(IReadOnlyList<Pt> corners, Random hand)
    {
        var points = new List<Pt> { corners[0] };
        for (var i = 1; i < corners.Count; i++)
        {
            points.AddRange(Line(corners[i - 1], corners[i], hand).Skip(1));
        }

        return points;
    }

    /// <summary>A line that bows and wavers a little between exact ends.</summary>
    private static List<Pt> Line(Pt from, Pt to, Random hand)
    {
        var length = Stroke.Distance(from, to);
        if (length == 0)
        {
            return [from, to];
        }

        var count = (int)Math.Clamp(length / 8, 2, 300);
        var most = Math.Min(3, length * 0.012);
        var (bow, waver) = ((hand.NextDouble() - 0.5) * 2 * most, (hand.NextDouble() - 0.5) * most);
        var (sideX, sideY) = (-(to.Y - from.Y) / length, (to.X - from.X) / length);
        var points = new List<Pt>(count + 1);
        for (var i = 0; i <= count; i++)
        {
            var share = (double)i / count;
            var off = (bow * Math.Sin(Math.PI * share)) + (waver * Math.Sin(Math.PI * 3 * share));
            points.Add(new(from.X + ((to.X - from.X) * share) + (sideX * off), from.Y + ((to.Y - from.Y) * share) + (sideY * off)));
        }

        points[^1] = to;
        return points;
    }

    /// <summary>A smooth curve through all the points (Catmull-Rom).</summary>
    private static List<Pt> Curve(IReadOnlyList<Pt> through)
    {
        const int steps = 16;
        var points = new List<Pt> { through[0] };
        for (var i = 0; i < through.Count - 1; i++)
        {
            var (a, b, c, d) = (through[Math.Max(0, i - 1)], through[i], through[i + 1], through[Math.Min(through.Count - 1, i + 2)]);
            for (var s = 1; s <= steps; s++)
            {
                var t = (double)s / steps;
                points.Add(new(Blend(a.X, b.X, c.X, d.X, t), Blend(a.Y, b.Y, c.Y, d.Y, t)));
            }
        }

        return points;

        static double Blend(double a, double b, double c, double d, double t) =>
            0.5 * ((2 * b) + ((c - a) * t) + (((2 * a) - (5 * b) + (4 * c) - d) * t * t) + (((3 * b) - a - (3 * c) + d) * t * t * t));
    }
}
