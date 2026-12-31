namespace Sarv.Core.Geometry;

/// <summary>Converts between the picture an AI is given and the real screen it was taken from.</summary>
public sealed record PixelMap(RectD Monitor, int ImageWidth, int ImageHeight)
{
    /// <summary>Large screens are shrunk so the long edge fits; small ones are never enlarged.</summary>
    public static PixelMap For(MonitorInfo m, int maxLongEdge = 1568)
    {
        var shrink = Math.Min(1, maxLongEdge / Math.Max(m.Bounds.Width, m.Bounds.Height));
        return new(m.Bounds, (int)Math.Round(m.Bounds.Width * shrink), (int)Math.Round(m.Bounds.Height * shrink));
    }

    /// <summary>Points outside the picture are moved to the nearest edge of the monitor.</summary>
    public Pt ToScreen(Pt image) => new(
        Math.Clamp(Monitor.X + (image.X * Monitor.Width / ImageWidth), Monitor.X, Monitor.Right),
        Math.Clamp(Monitor.Y + (image.Y * Monitor.Height / ImageHeight), Monitor.Y, Monitor.Bottom));

    public Pt ToImage(Pt screen) => new(
        (screen.X - Monitor.X) * ImageWidth / Monitor.Width,
        (screen.Y - Monitor.Y) * ImageHeight / Monitor.Height);
}
