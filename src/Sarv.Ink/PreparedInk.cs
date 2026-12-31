using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Vortice.DirectWrite;

namespace Sarv.Ink;

/// <summary>
/// Everything about one drawing that does not depend on a graphics card: its strokes, its text, how long it takes and
/// where its ink will be. The same command, seed and style always give the same.
/// </summary>
public sealed class PreparedInk : IDisposable
{
    internal const float HighlightOpacity = 0.35f;

    private const double UnitsPerSecond = 14;
    private const double LongestText = 2.5;

    private readonly StrokeClock _clock;
    private readonly Pt? _ownTextAt;

    public PreparedInk(ScriptCommand command, int seed, InkStyle style)
    {
        Style = style;
        (var text, _ownTextAt) = command switch
        {
            WrittenText t => (t.Text, t.At),
            PointedLabel l => (l.Text, l.At),
            Circle c => (c.Label, null),
            Box b => (b.Label, null),
            Polyline p => (p.Label, null),
            _ => ((string?)null, (Pt?)null),
        };
        if (text is not null)
        {
            Text = Write(text, style);
            LabelSize = new(Text.Layout.Metrics.Width, Text.Layout.Metrics.Height);
        }

        IsHighlight = command is Box { Filled: true };
        Strokes = StrokeClock.Motions(StrokeBuilder.Build(command, seed, style.Scale, LabelSize), style);
        _clock = new(Strokes);
        Duration = _clock.Duration + TimeSpan.FromSeconds(Text is null ? 0 : (Text.Units.Count + 1) / Text.UnitsPerSecond);
    }

    public InkStyle Style { get; }

    /// <summary>How long it takes to be drawn in full. Nothing changes after that.</summary>
    public TimeSpan Duration { get; }

    /// <summary>The size of its text, or zero when it has none.</summary>
    public Vector2 LabelSize { get; }

    internal bool IsHighlight { get; }

    internal IReadOnlyList<PenMotion> Strokes { get; }

    internal Written? Text { get; }

    /// <param name="labelAt">The top left corner of a shape's label. Texts and pointed labels have their own place.</param>
    public RectD Bounds(Pt? labelAt)
    {
        var pieces = Pieces(labelAt).ToList();
        if (pieces.Count == 0)
        {
            return default;
        }

        var (left, top) = (pieces.Min(p => p.X), pieces.Min(p => p.Y));
        return new(left, top, pieces.Max(p => p.Right) - left, pieces.Max(p => p.Bottom) - top);
    }

    /// <summary>Small rectangles that together cover all of its ink: one for each bit of a stroke and one for the text.</summary>
    /// <inheritdoc cref="Bounds" path="/param"/>
    public IEnumerable<RectD> Pieces(Pt? labelAt)
    {
        foreach (var stroke in Strokes)
        {
            for (var i = 1; i < stroke.Points.Count; i++)
            {
                var (a, b) = (stroke.Points[i - 1], stroke.Points[i]);
                var up = Math.Max(stroke.Widths[i - 1], stroke.Widths[i]) / 2;
                var across = stroke.IsMarker ? 0 : up;
                var (left, top) = (Math.Min(a.X, b.X) - across, Math.Min(a.Y, b.Y) - up);
                yield return new(left, top, Math.Max(a.X, b.X) + across - left, Math.Max(a.Y, b.Y) + up - top);
            }
        }

        if (Text is not null && (_ownTextAt ?? labelAt) is { } at)
        {
            yield return new(at.X, at.Y, LabelSize.X, LabelSize.Y);
        }
    }

    public void Dispose() => Text?.Layout.Dispose();

    /// <summary>How much of a stroke is drawn by now.</summary>
    internal double VisibleLength(int stroke, TimeSpan sinceStart) => _clock.VisibleLength(stroke, sinceStart);

    /// <summary>How many units of the text are written by now, with a fraction for the one being written.</summary>
    internal double UnitsWritten(TimeSpan sinceStart) =>
        Text is null ? 0 : Math.Clamp((sinceStart - _clock.Duration).TotalSeconds * Text.UnitsPerSecond, 0, Text.Units.Count);

    internal Vector2 TextAt(Vector2 labelAt) => _ownTextAt is { } own ? new((float)own.X, (float)own.Y) : labelAt;

    private static Written Write(string text, InkStyle style)
    {
        var units = TextReveal.Units(text);
        var starts = new int[units.Count + 1];
        for (var i = 0; i < units.Count; i++)
        {
            starts[i + 1] = starts[i] + units[i].Length;
        }

        return new(
            Handwriting.Shared.Layout(text, style.TextSize, style.LineWidth), units, starts,
            Math.Max(UnitsPerSecond, (units.Count + 1) / LongestText));
    }

    internal sealed record Written(IDWriteTextLayout Layout, IReadOnlyList<string> Units, int[] Starts, double UnitsPerSecond);
}
