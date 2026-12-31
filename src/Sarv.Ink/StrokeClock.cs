namespace Sarv.Ink;

/// <summary>Says how much of each stroke is visible at a moment, as if one pen drew them in turn.</summary>
public sealed class StrokeClock
{
    private const double LongestShape = 1.5;

    private readonly double[] _starts;
    private readonly Func<int, double, double> _lengthAt;

    /// <summary>A pen that never changes its speed.</summary>
    public StrokeClock(IReadOnlyList<Stroke> strokes, double pixelsPerSecond = 900)
        : this([.. strokes.Select(s => s.Length / pixelsPerSecond)], (i, seconds) => Math.Clamp(seconds * pixelsPerSecond, 0, strokes[i].Length))
    {
    }

    /// <summary>A pen moved by a hand. A long shape is drawn faster, so that nobody has to wait for it.</summary>
    public StrokeClock(IReadOnlyList<Stroke> strokes, InkStyle style)
        : this(Motions(strokes, style))
    {
    }

    internal StrokeClock(IReadOnlyList<PenMotion> motions)
        : this([.. motions.Select(m => m.Duration)], (i, seconds) => motions[i].LengthAt(seconds))
    {
    }

    private StrokeClock(double[] seconds, Func<int, double, double> lengthAt)
    {
        _lengthAt = lengthAt;
        _starts = new double[seconds.Length + 1];
        for (var i = 0; i < seconds.Length; i++)
        {
            _starts[i + 1] = _starts[i] + seconds[i];
        }

        Duration = TimeSpan.FromSeconds(_starts[^1]);
    }

    public TimeSpan Duration { get; }

    public double VisibleLength(int stroke, TimeSpan elapsed) => _lengthAt(stroke, elapsed.TotalSeconds - _starts[stroke]);

    internal static IReadOnlyList<PenMotion> Motions(IReadOnlyList<Stroke> strokes, InkStyle style)
    {
        PenMotion[] motions = [.. strokes.Select(s => PenMotion.Of(s, style.Scale))];
        var total = motions.Sum(m => m.Duration);
        return total <= LongestShape ? motions : [.. motions.Select(m => m.InTime(LongestShape / total))];
    }
}
