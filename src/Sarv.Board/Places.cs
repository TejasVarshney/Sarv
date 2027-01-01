using Sarv.Core.Geometry;

namespace Sarv.Board;

internal static class Places
{
    public static double DistanceTo(this Pt from, Pt to) => Math.Sqrt(((from.X - to.X) * (from.X - to.X)) + ((from.Y - to.Y) * (from.Y - to.Y)));

    /// <summary>Finer than anybody sees, and short in the file.</summary>
    public static Pt Rounded(this Pt at) => new(Math.Round(at.X, 2), Math.Round(at.Y, 2));
}
