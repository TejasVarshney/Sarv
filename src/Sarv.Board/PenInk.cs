using System.Numerics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Vortice.Direct2D1;

namespace Sarv.Board;

/// <summary>
/// The student's strokes as shapes on the graphics card. A stroke is cut into pieces that never change again, so while it
/// is drawn only its last piece is made anew, and the same pieces serve when it is finished.
/// </summary>
internal sealed class PenInk(ID2D1Factory1 shapes, ID2D1DeviceContext1 context, ID2D1StrokeStyle round) : IDisposable
{
    /// <summary>How many points a piece has.</summary>
    private const int Piece = 32;

    /// <summary>In units of the board. It must be too little to see in the closest view.</summary>
    private const float Exactness = 0.05f;

    private readonly Dictionary<PenStroke, Line> _strokes = new(ReferenceEqualityComparer.Instance);
    private (PenTrail Trail, Line Line)? _live;

    public void Draw(PenStroke stroke, ID2D1Brush chalk)
    {
        if (!_strokes.TryGetValue(stroke, out var line))
        {
            line = new(stroke.Width);
            line.Points.AddRange(stroke.Points);
            line.Pressures.AddRange(stroke.Pressures ?? []);
            _strokes[stroke] = line;
        }

        Draw(line, chalk);
    }

    /// <summary>Draws as much of a stroke as there is by now.</summary>
    public void Draw(in ShownTrail shown, ID2D1Brush chalk)
    {
        if (_live is not { } live || live.Trail != shown.Trail)
        {
            LetGoOfTrail();
            _live = live = (shown.Trail, new(shown.Trail.Width));
        }

        live.Line.ReadOn(live.Trail, shown.Count);
        Draw(live.Line, chalk);
    }

    /// <summary>The trail is not drawn any more. What it has become keeps its pieces.</summary>
    public void LetGoOfTrail()
    {
        if (_live is not { } live)
        {
            return;
        }

        _live = null;
        if (live.Trail.Result is { } stroke && !_strokes.ContainsKey(stroke))
        {
            live.Line.ReadOn(live.Trail, stroke.Points.Count);
            _strokes[stroke] = live.Line;
        }
        else
        {
            live.Line.Dispose();
        }
    }

    /// <summary>Lets go of all strokes but these.</summary>
    public void Keep(HashSet<PenStroke> strokes)
    {
        foreach (var gone in _strokes.Keys.Where(s => !strokes.Contains(s)).ToList())
        {
            _strokes[gone].Dispose();
            _strokes.Remove(gone);
        }
    }

    public void Dispose()
    {
        _live?.Line.Dispose();
        foreach (var line in _strokes.Values)
        {
            line.Dispose();
        }

        _strokes.Clear();
        _live = null;
    }

    private static Vector2 At(Pt point) => new((float)point.X, (float)point.Y);

    private void Draw(Line line, ID2D1Brush chalk)
    {
        var count = line.Points.Count;
        if (count == 0)
        {
            return;
        }

        // Each point bends the line from the middle before it to the middle after it. So a bend needs the point after it.
        while ((line.Pieces.Count + 1) * Piece < count - 1)
        {
            line.Pieces.Add(Make(line, line.Pieces.Count * Piece, (line.Pieces.Count + 1) * Piece, isEnd: false));
        }

        if (line.Made != count)
        {
            line.End?.Dispose();
            line.End = null;
            line.End = Make(line, line.Pieces.Count * Piece, count - 1, isEnd: true);
            line.Made = count;
        }

        foreach (var piece in line.Pieces)
        {
            context.DrawGeometryRealization(piece, chalk);
        }

        context.DrawGeometryRealization(line.End!, chalk);
    }

    /// <summary>The bends of the points after <paramref name="from"/> up to <paramref name="to"/>, or to the last point of all.</summary>
    private ID2D1GeometryRealization Make(Line line, int from, int to, bool isEnd)
    {
        var points = line.Points;
        if (points.Count == 1)
        {
            using var dot = shapes.CreateEllipseGeometry(new(At(points[0]), line.RadiusAt(0), line.RadiusAt(0)));
            return context.CreateFilledGeometryRealization(dot, Exactness);
        }

        var bends = Enumerable.Range(from + 1, isEnd ? to - from - 1 : to - from);
        var start = from == 0 ? At(points[0]) : Middle(from);
        using var shape = shapes.CreatePathGeometry();
        if (line.Pressures.Count == 0)
        {
            using (var sink = shape.Open())
            {
                sink.BeginFigure(start, FigureBegin.Hollow);
                foreach (var i in bends)
                {
                    sink.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = At(points[i]), Point2 = Middle(i) });
                }

                if (isEnd)
                {
                    sink.AddLine(At(points[^1]));
                }

                sink.EndFigure(FigureEnd.Open);
                sink.Close();
            }

            return context.CreateStrokedGeometryRealization(shape, Exactness, (float)line.Width, round);
        }

        using (var sink = shape.Open())
        {
            // The pieces of the line lie on each other, and together they are one shape.
            sink.SetFillMode(FillMode.Winding);
            var (at, radius) = (start, from == 0 ? line.RadiusAt(0) : MiddleRadius(from));
            foreach (var i in bends)
            {
                Bend(sink, ref at, ref radius, At(points[i]), line.RadiusAt(i), Middle(i), MiddleRadius(i));
            }

            if (isEnd)
            {
                Band(sink, at, radius, At(points[^1]), line.RadiusAt(points.Count - 1));
            }

            sink.Close();
        }

        return context.CreateFilledGeometryRealization(shape, Exactness);

        Vector2 Middle(int i) => (At(points[i]) + At(points[i + 1])) / 2;

        float MiddleRadius(int i) => (line.RadiusAt(i) + line.RadiusAt(i + 1)) / 2;
    }

    private static void Bend(ID2D1GeometrySink sink, ref Vector2 from, ref float fromRadius, Vector2 through, float radius, Vector2 to, float toRadius)
    {
        const float step = 1.5f;
        var (start, startRadius) = (from, fromRadius);
        var parts = Math.Clamp((int)Math.Ceiling((Vector2.Distance(start, through) + Vector2.Distance(through, to)) / step), 1, 24);
        for (var i = 1; i <= parts; i++)
        {
            var t = i / (float)parts;
            var (a, b, c) = ((1 - t) * (1 - t), 2 * t * (1 - t), t * t);
            var (next, nextRadius) = ((a * start) + (b * through) + (c * to), (a * startRadius) + (b * radius) + (c * toRadius));
            Band(sink, from, fromRadius, next, nextRadius);
            (from, fromRadius) = (next, nextRadius);
        }
    }

    /// <summary>A short straight line with round ends, wider at one of them. All go round the same way, so none cuts a hole.</summary>
    private static void Band(ID2D1GeometrySink sink, Vector2 from, float fromRadius, Vector2 to, float toRadius)
    {
        var along = to - from;
        if (along.LengthSquared() < 1e-6f)
        {
            return;
        }

        along = Vector2.Normalize(along);
        var side = new Vector2(-along.Y, along.X);
        sink.BeginFigure(from + (side * fromRadius), FigureBegin.Filled);
        Round(from - (side * fromRadius), fromRadius);
        sink.AddLine(to - (side * toRadius));
        Round(to + (side * toRadius), toRadius);
        sink.EndFigure(FigureEnd.Closed);

        void Round(Vector2 end, float radius) =>
            sink.AddArc(new ArcSegment(end, new(radius, radius), 0, SweepDirection.Clockwise, ArcSize.Small));
    }

    /// <summary>A stroke and what there is of its shape.</summary>
    private sealed class Line(double width) : IDisposable
    {
        public double Width => width;

        public List<Pt> Points { get; } = [];

        /// <summary>None, or one for each point.</summary>
        public List<double> Pressures { get; } = [];

        /// <summary>They never change again.</summary>
        public List<ID2D1GeometryRealization> Pieces { get; } = [];

        /// <summary>What comes after the last of them.</summary>
        public ID2D1GeometryRealization? End { get; set; }

        /// <summary>For how many points the end was made.</summary>
        public int Made { get; set; }

        /// <summary>Half of the width there. Pressed as most hands do, it is the width of the stroke.</summary>
        public float RadiusAt(int point) => (float)(width / 2 * (Pressures.Count == 0 ? 1 : 0.35 + (1.3 * Pressures[point])));

        public void ReadOn(PenTrail trail, int count)
        {
            if (count > Points.Count)
            {
                trail.Read(count, Points, Pressures);
            }
        }

        public void Dispose()
        {
            Pieces.ForEach(p => p.Dispose());
            Pieces.Clear();
            End?.Dispose();
            (End, Made) = (null, 0);
        }
    }
}
