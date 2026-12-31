using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Box = Sarv.Core.Script.Box;

namespace Sarv.Ink;

/// <summary>
/// Draws scene items as if by hand. Items are in screen pixels; set the context's transform to move them to
/// where they belong on the surface. It keeps what it prepared for each item until <see cref="Forget"/>, so use one
/// renderer per context and make a new one when the context changes.
/// </summary>
public sealed class InkRenderer : IDisposable
{
    private const float Gap = 6;
    private const float Exactness = 0.25f;

    // The board can be looked at three times as large.
    private const float ExactnessOnBoard = 0.08f;

    private readonly Dictionary<Guid, Kept> _prepared = [];
    private readonly InkStyle _style;
    private readonly ID2D1DeviceContext1 _context;
    private readonly ID2D1Factory _shapes;
    private readonly ID2D1SolidColorBrush _ink;
    private readonly ID2D1SolidColorBrush _arriving;
    private readonly ID2D1SolidColorBrush _unwritten;

    /// <summary>With the normal pen, for a drawing that belongs to no monitor.</summary>
    public InkRenderer(ID2D1DeviceContext context)
        : this(context, InkStyle.Normal)
    {
    }

    public InkRenderer(ID2D1DeviceContext context, InkStyle style)
    {
        _style = style;
        _context = context.QueryInterface<ID2D1DeviceContext1>();
        _shapes = _context.Factory;
        _ink = _context.CreateSolidColorBrush(style.Pen);
        _arriving = _context.CreateSolidColorBrush(style.Pen);
        _unwritten = _context.CreateSolidColorBrush(new Color4(0, 0, 0, 0));
    }

    /// <summary>How many items it keeps something for.</summary>
    internal int Prepared => _prepared.Count;

    /// <summary>How long the item takes to be drawn in full. Nothing changes after that.</summary>
    public TimeSpan Duration(SceneItem item) => Prepare(item).Ink.Duration;

    /// <summary>The size of the item's text, or zero when it has none.</summary>
    public Vector2 LabelSize(SceneItem item) => Prepare(item).Ink.LabelSize;

    /// <summary>Draws the item with its label right above it.</summary>
    public void Draw(SceneItem item, TimeSpan sinceStart, float opacity)
    {
        var size = LabelSize(item);
        Draw(item, sinceStart, opacity, item.Command switch
        {
            Circle c => new((float)c.Center.X - (size.X / 2), (float)(c.Center.Y - c.Ry) - size.Y - Gap),
            Box b => new((float)b.Rect.X, (float)b.Rect.Y - size.Y - Gap),
            Polyline p => At(p.Points[0]) - new Vector2(size.X / 2, size.Y + Gap),
            _ => default,
        });
    }

    /// <summary>Draws the item as far as the hand has got after <paramref name="sinceStart"/>.</summary>
    /// <param name="labelAt">The top left corner of a shape's label. Texts and pointed labels have their own place.</param>
    public void Draw(SceneItem item, TimeSpan sinceStart, float opacity, Vector2 labelAt) =>
        Draw(_context, Prepare(item), sinceStart, opacity, labelAt);

    /// <summary>
    /// Keeps ink that was prepared with a text size of its own, and makes everything now that finished ink needs.
    /// <see cref="Forget"/> disposes it.
    /// </summary>
    /// <returns>The name to draw and forget it by.</returns>
    internal Guid Keep(PreparedInk ink)
    {
        var id = Guid.NewGuid();
        var prepared = _prepared[id] = new(ink, new ID2D1GeometryRealization?[ink.Strokes.Count]);
        try
        {
            for (var i = 0; i < ink.Strokes.Count; i++)
            {
                prepared.Whole[i] = Whole(ink.Strokes[i], ExactnessOnBoard);
            }
        }
        catch
        {
            Forget([id]);
            throw;
        }

        return id;
    }

    /// <summary>Draws ink from <see cref="Keep"/>.</summary>
    /// <param name="on">Any context of the same graphics device.</param>
    internal void Draw(ID2D1DeviceContext1 on, Guid kept, TimeSpan sinceStart, float opacity, Vector2 labelAt) =>
        Draw(on, _prepared[kept], sinceStart, opacity, labelAt);

    private void Draw(ID2D1DeviceContext1 on, Kept prepared, TimeSpan sinceStart, float opacity, Vector2 labelAt)
    {
        var ink = prepared.Ink;
        _ink.Opacity = ink.IsHighlight ? opacity * PreparedInk.HighlightOpacity : opacity;
        for (var i = 0; i < ink.Strokes.Count; i++)
        {
            var visible = ink.VisibleLength(i, sinceStart);
            if (visible > 0)
            {
                DrawStroke(on, prepared, i, visible);
            }
        }

        _ink.Opacity = opacity;
        if (ink.Text is { } text && ink.UnitsWritten(sinceStart) is > 0 and var written)
        {
            DrawText(on, prepared, text, ink.TextAt(labelAt), written, opacity);
        }
    }

    /// <summary>Lets go of what was prepared for items that are gone.</summary>
    public void Forget(IEnumerable<Guid> gone)
    {
        foreach (var id in gone)
        {
            if (_prepared.Remove(id, out var prepared))
            {
                prepared.Dispose();
            }
        }
    }

    public void Dispose()
    {
        Forget([.. _prepared.Keys]);
        _unwritten.Dispose();
        _arriving.Dispose();
        _ink.Dispose();
        _shapes.Dispose();
        _context.Dispose();
    }

    private void DrawStroke(ID2D1DeviceContext1 on, Kept prepared, int index, double visible)
    {
        var stroke = prepared.Ink.Strokes[index];
        if (visible >= stroke.Length)
        {
            // Finished strokes are drawn again and again, so the graphics card keeps their shape.
            on.DrawGeometryRealization(prepared.Whole[index] ??= Whole(stroke, Exactness), _ink);
            return;
        }

        using var part = Shape(stroke, visible);
        on.FillGeometry(part, _ink);
    }

    private ID2D1GeometryRealization Whole(PenMotion stroke, float exactness)
    {
        using var shape = Shape(stroke, stroke.Length);
        return _context.CreateFilledGeometryRealization(shape, exactness);
    }

    /// <summary>
    /// The line as one filled shape, made of a piece for each bit of the stroke and a disc at its ends and corners. All
    /// pieces turn the same way round, so where they overlap the shape stays filled and is painted once.
    /// </summary>
    private ID2D1PathGeometry Shape(PenMotion stroke, double visible)
    {
        const double corner = 0.35;
        var points = stroke.UpTo(visible);
        var shape = _shapes.CreatePathGeometry();
        using var sink = shape.Open();
        sink.SetFillMode(FillMode.Winding);
        var sides = Sides(points);
        for (var i = 1; i < points.Length; i++)
        {
            Fill(sink, [
                At(points[i - 1].At) + sides[i - 1], At(points[i].At) + sides[i],
                At(points[i].At) - sides[i], At(points[i - 1].At) - sides[i - 1]]);
        }

        for (var i = 0; i < points.Length && !stroke.IsMarker; i++)
        {
            if (i == 0 || i == points.Length - 1 || Math.Abs(PenMotion.Turn(points[i - 1].At, points[i].At, points[i + 1].At)) > corner)
            {
                Fill(sink, Disc(At(points[i].At), (float)points[i].Width / 2));
            }
        }

        sink.Close();
        return shape;
    }

    private static void Fill(ID2D1GeometrySink sink, Vector2[] corners)
    {
        sink.BeginFigure(corners[0], FigureBegin.Filled);
        sink.AddLines(corners[1..]);
        sink.EndFigure(FigureEnd.Closed);
    }

    /// <summary>From each point to the edge of the line beside it.</summary>
    private static Vector2[] Sides((Pt At, double Width)[] points)
    {
        var sides = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var along = At(points[Math.Min(i + 1, points.Length - 1)].At) - At(points[Math.Max(i - 1, 0)].At);
            sides[i] = along.LengthSquared() > 0 ? Vector2.Normalize(new(-along.Y, along.X)) * (float)(points[i].Width / 2) : default;
        }

        return sides;
    }

    private static Vector2[] Disc(Vector2 centre, float radius)
    {
        var corners = new Vector2[16];
        for (var i = 0; i < corners.Length; i++)
        {
            var (sin, cos) = MathF.SinCos(-MathF.Tau * i / corners.Length);
            corners[i] = centre + (new Vector2(cos, sin) * radius);
        }

        return corners;
    }

    /// <summary>
    /// The whole text is laid out once and the part not yet written is made invisible, so letters that join never
    /// change shape or move while the text is being written.
    /// </summary>
    private void DrawText(ID2D1DeviceContext1 on, Kept prepared, PreparedInk.Written text, Vector2 at, double written, float opacity)
    {
        var whole = (int)written;
        var end = (uint)text.Starts[^1];
        if (whole == text.Units.Count)
        {
            // Finished texts are drawn again and again, and colouring their parts takes longer than drawing them.
            if (!prepared.HasOneColour)
            {
                text.Layout.SetDrawingEffect(null, new TextRange(0, end));
                prepared.HasOneColour = true;
            }

            on.DrawTextLayout(at, text.Layout, _ink, DrawTextOptions.None);
            return;
        }

        prepared.HasOneColour = false;
        var arrivingFrom = (uint)text.Starts[whole];
        var arrivingTo = (uint)text.Starts[Math.Min(whole + 1, text.Units.Count)];
        Colour(0, arrivingFrom, _ink);
        _arriving.Opacity = opacity * (float)(written - whole);
        Colour(arrivingFrom, arrivingTo, _arriving);
        Colour(arrivingTo, end, _unwritten);
        on.DrawTextLayout(at, text.Layout, _ink, DrawTextOptions.None);

        void Colour(uint from, uint to, ID2D1SolidColorBrush brush)
        {
            if (to > from)
            {
                text.Layout.SetDrawingEffect(brush, new TextRange(from, to - from));
            }
        }
    }

    private Kept Prepare(SceneItem item)
    {
        if (!_prepared.TryGetValue(item.Id, out var prepared))
        {
            var ink = new PreparedInk(item.Command, item.Id.GetHashCode(), _style);
            _prepared[item.Id] = prepared = new(ink, new ID2D1GeometryRealization?[ink.Strokes.Count]);
        }

        return prepared;
    }

    private static Vector2 At(Pt p) => new((float)p.X, (float)p.Y);

    private sealed record Kept(PreparedInk Ink, ID2D1GeometryRealization?[] Whole) : IDisposable
    {
        /// <summary>Whether no part of the text has a brush of its own.</summary>
        public bool HasOneColour { get; set; } = true;

        public void Dispose()
        {
            foreach (var whole in Whole)
            {
                whole?.Dispose();
            }

            Ink.Dispose();
        }
    }
}
