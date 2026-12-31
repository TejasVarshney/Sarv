namespace Sarv.Core.Geometry;

public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    /// <summary>Left and top edges are inside; right and bottom edges are not.</summary>
    public bool Contains(Pt p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public RectD Inflate(double by) => new(X - by, Y - by, Math.Max(0, Width + 2 * by), Math.Max(0, Height + 2 * by));

    /// <summary>The shared area. Rectangles that do not overlap give one with no width and no height.</summary>
    public RectD Intersect(RectD other)
    {
        var x = Math.Max(X, other.X);
        var y = Math.Max(Y, other.Y);
        var width = Math.Min(Right, other.Right) - x;
        var height = Math.Min(Bottom, other.Bottom) - y;
        return width > 0 && height > 0 ? new(x, y, width, height) : new(x, y, 0, 0);
    }
}
