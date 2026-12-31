namespace Sarv.Ink;

/// <summary>Says how much of each stroke is visible at a moment, as if one pen drew them in turn.</summary>
public sealed class StrokeClock(IReadOnlyList<Stroke> strokes, double pixelsPerSecond = 900)
{
    public TimeSpan Duration { get; } = TimeSpan.FromSeconds(strokes.Sum(s => s.Length) / pixelsPerSecond);

    public double VisibleLength(int stroke, TimeSpan elapsed)
    {
        var drawnBefore = 0.0;
        for (var i = 0; i < stroke; i++)
        {
            drawnBefore += strokes[i].Length;
        }

        return Math.Clamp((elapsed.TotalSeconds * pixelsPerSecond) - drawnBefore, 0, strokes[stroke].Length);
    }
}
