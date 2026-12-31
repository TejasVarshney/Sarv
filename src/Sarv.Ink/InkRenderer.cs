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
/// where they belong on the surface. It keeps what it prepared for each item, so use one renderer per context
/// and make a new one when the context changes.
/// </summary>
public sealed class InkRenderer(ID2D1DeviceContext context) : IDisposable
{
    private const string LatinFont = "Segoe Print";
    private const string DevanagariFont = "Nirmala UI";
    private const double UnitsPerSecond = 14;
    private const float HighlightOpacity = 0.35f;
    private const float Gap = 6;

    private static readonly Color4 Pen = new(1f, 0.23f, 0.42f, 1f);

    private readonly Dictionary<Guid, Prepared> _prepared = [];
    private readonly IDWriteFactory _writing = DWrite.DWriteCreateFactory<IDWriteFactory>();
    private readonly ID2D1Factory _shapes = context.Factory;
    private readonly ID2D1SolidColorBrush _ink = context.CreateSolidColorBrush(Pen);
    private readonly ID2D1SolidColorBrush _arriving = context.CreateSolidColorBrush(Pen);
    private readonly ID2D1SolidColorBrush _unwritten = context.CreateSolidColorBrush(new Color4(0, 0, 0, 0));
    private readonly ID2D1StrokeStyle _round = context.Factory.CreateStrokeStyle(new StrokeStyleProperties
    {
        StartCap = CapStyle.Round, EndCap = CapStyle.Round, LineJoin = LineJoin.Round,
    });

    /// <summary>How long the item takes to be drawn in full. Nothing changes after that.</summary>
    public TimeSpan Duration(SceneItem item) => Prepare(item).Duration;

    /// <summary>Draws the item as far as the hand has got after <paramref name="sinceStart"/>.</summary>
    public void Draw(SceneItem item, TimeSpan sinceStart, float opacity)
    {
        var prepared = Prepare(item);
        var highlight = item.Command is Box { Filled: true };
        _ink.Opacity = highlight ? opacity * HighlightOpacity : opacity;
        for (var i = 0; i < prepared.Strokes.Count; i++)
        {
            var visible = prepared.Clock.VisibleLength(i, sinceStart);
            if (visible > 0)
            {
                DrawStroke(prepared, i, visible, highlight ? null : _round);
            }
        }

        _ink.Opacity = opacity;
        if (prepared.Text is { } text)
        {
            DrawText(text, sinceStart - prepared.Clock.Duration, opacity);
        }
    }

    public void Dispose()
    {
        foreach (var prepared in _prepared.Values)
        {
            foreach (var whole in prepared.Whole)
            {
                whole?.Dispose();
            }

            prepared.Text?.Layout.Dispose();
        }

        _prepared.Clear();
        _round.Dispose();
        _unwritten.Dispose();
        _arriving.Dispose();
        _ink.Dispose();
        _shapes.Dispose();
        _writing.Dispose();
    }

    private void DrawStroke(Prepared prepared, int index, double visible, ID2D1StrokeStyle? style)
    {
        var stroke = prepared.Strokes[index];
        if (visible >= stroke.Length)
        {
            prepared.Whole[index] ??= Shape(stroke, stroke.Length);
            context.DrawGeometry(prepared.Whole[index]!, _ink, (float)stroke.Width, style!);
            return;
        }

        using var part = Shape(stroke, visible);
        context.DrawGeometry(part, _ink, (float)stroke.Width, style!);
    }

    private ID2D1PathGeometry Shape(Stroke stroke, double visible)
    {
        var shape = _shapes.CreatePathGeometry();
        using var sink = shape.Open();
        sink.BeginFigure(At(stroke.Points[0]), FigureBegin.Hollow);
        var left = visible;
        for (var i = 1; i < stroke.Points.Count && left > 0; i++)
        {
            var (from, to) = (stroke.Points[i - 1], stroke.Points[i]);
            var length = Stroke.Distance(from, to);
            var share = length <= left ? 1 : left / length;
            sink.AddLine(new Vector2((float)(from.X + ((to.X - from.X) * share)), (float)(from.Y + ((to.Y - from.Y) * share))));
            left -= length;
        }

        sink.EndFigure(FigureEnd.Open);
        sink.Close();
        return shape;
    }

    /// <summary>
    /// The whole text is laid out once and the part not yet written is made invisible, so letters that join never
    /// change shape or move while the text is being written.
    /// </summary>
    private void DrawText(Written text, TimeSpan sinceStart, float opacity)
    {
        var written = sinceStart.TotalSeconds * UnitsPerSecond;
        if (written <= 0)
        {
            return;
        }

        var whole = Math.Min((int)written, text.Units.Count);
        var end = (uint)text.Starts[^1];
        var arrivingFrom = (uint)text.Starts[whole];
        var arrivingTo = (uint)text.Starts[Math.Min(whole + 1, text.Units.Count)];
        Colour(0, arrivingFrom, _ink);
        _arriving.Opacity = opacity * (float)(written - Math.Truncate(written));
        Colour(arrivingFrom, arrivingTo, _arriving);
        Colour(arrivingTo, end, _unwritten);
        context.DrawTextLayout(text.At, text.Layout, _ink, DrawTextOptions.None);

        void Colour(uint from, uint to, ID2D1SolidColorBrush brush)
        {
            if (to > from)
            {
                text.Layout.SetDrawingEffect(brush, new TextRange(from, to - from));
            }
        }
    }

    private Prepared Prepare(SceneItem item)
    {
        if (_prepared.TryGetValue(item.Id, out var known))
        {
            return known;
        }

        var strokes = StrokeBuilder.Build(item.Command, item.Id.GetHashCode());
        var clock = new StrokeClock(strokes);
        var text = item.Command switch
        {
            WrittenText t => Write(t.Text, _ => At(t.At)),
            PointedLabel l => Write(l.Text, _ => At(l.At)),
            Circle { Label: { } label } c => Write(label, size => new((float)c.Center.X - (size.X / 2), (float)(c.Center.Y - c.Ry) - size.Y - Gap)),
            Box { Label: { } label } b => Write(label, size => new((float)b.Rect.X, (float)b.Rect.Y - size.Y - Gap)),
            Polyline { Label: { } label } p => Write(label, size => At(p.Points[0]) - new Vector2(size.X / 2, size.Y + Gap)),
            _ => null,
        };
        var duration = clock.Duration + TimeSpan.FromSeconds(text is null ? 0 : (text.Units.Count + 1) / UnitsPerSecond);
        return _prepared[item.Id] = new(strokes, clock, new ID2D1PathGeometry?[strokes.Count], text, duration);
    }

    private Written Write(string text, Func<Vector2, Vector2> place)
    {
        using var format = _writing.CreateTextFormat(LatinFont, null!, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, (float)StrokeBuilder.TextSize, "en-us");
        var layout = _writing.CreateTextLayout(text, format, 4000, 1000);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is >= '\u0900' and <= '\u097F' or '\u200C' or '\u200D')
            {
                layout.SetFontFamilyName(DevanagariFont, new TextRange((uint)i, 1));
            }
        }

        var units = TextReveal.Units(text);
        var starts = new int[units.Count + 1];
        for (var i = 0; i < units.Count; i++)
        {
            starts[i + 1] = starts[i] + units[i].Length;
        }

        var size = new Vector2(layout.Metrics.Width, layout.Metrics.Height);
        return new(layout, units, starts, place(size));
    }

    private static Vector2 At(Pt p) => new((float)p.X, (float)p.Y);

    private sealed record Written(IDWriteTextLayout Layout, IReadOnlyList<string> Units, int[] Starts, Vector2 At);

    private sealed record Prepared(
        IReadOnlyList<Stroke> Strokes, StrokeClock Clock, ID2D1PathGeometry?[] Whole, Written? Text, TimeSpan Duration);
}
