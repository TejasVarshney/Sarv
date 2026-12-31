using Sarv.Core.Geometry;

namespace Sarv.Ink;

/// <summary>One movement of the pen.</summary>
/// <param name="Length">Distance along the points, in pixels.</param>
public sealed record Stroke(IReadOnlyList<Pt> Points, double Width, double Length)
{
    /// <summary>A broad marker, with straight ends and the same width all along.</summary>
    public bool IsMarker { get; init; }

    public static Stroke Through(IReadOnlyList<Pt> points, double width)
    {
        var length = 0.0;
        for (var i = 1; i < points.Count; i++)
        {
            length += Distance(points[i - 1], points[i]);
        }

        return new(points, width, length);
    }

    internal static double Distance(Pt a, Pt b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
}
