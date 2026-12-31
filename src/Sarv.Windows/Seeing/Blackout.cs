using Sarv.Core.Geometry;

namespace Sarv.Windows.Seeing;

/// <summary>Paints password fields black.</summary>
internal static class Blackout
{
    /// <summary>So that nothing shows at the edges, also after the picture was made smaller.</summary>
    private const int Margin = 4;

    /// <param name="fields">In screen pixels.</param>
    /// <returns>A new picture, or the same one when no field is on this monitor. The given one is never changed: it is also used for following the page.</returns>
    public static CapturedFrame Paint(CapturedFrame frame, IEnumerable<RectD> fields)
    {
        var whole = new RectD(0, 0, frame.Width, frame.Height);
        var (left, top) = (frame.Monitor.Bounds.X, frame.Monitor.Bounds.Y);
        var black = fields.Where(f => f is { Width: > 0, Height: > 0 })
            .Select(f => (f with { X = f.X - left, Y = f.Y - top }).Inflate(Margin).Intersect(whole))
            .Where(f => f is { Width: > 0, Height: > 0 })
            .ToList();
        if (black.Count == 0)
        {
            return frame;
        }

        var pixels = frame.Bgra.ToArray();
        foreach (var field in black)
        {
            var (from, to) = ((int)Math.Floor(field.X), (int)Math.Ceiling(field.Right));
            for (var y = (int)Math.Floor(field.Y); y < (int)Math.Ceiling(field.Bottom); y++)
            {
                pixels.AsSpan((y * frame.Stride) + (from * 4), (to - from) * 4).Clear();
            }
        }

        return frame with { Bgra = pixels };
    }
}
