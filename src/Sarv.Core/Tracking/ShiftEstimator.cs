using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Sarv.Core.Tracking;

/// <summary>How far the content moved. Negative Dy means it moved up, as when scrolling down.</summary>
public readonly record struct Shift(int Dx, int Dy, bool Found);

/// <summary>
/// Finds how far a page scrolled between two pictures, by looking for the one shift at which the detailed parts
/// agree. When several shifts fit about as well, or none does, it says so rather than guess.
/// </summary>
public static class ShiftEstimator
{
    private const byte ContrastLevels = 8;
    private const byte SameLevels = 10;
    private const int MinPixels = 200;
    private const double MinOverlap = 0.08;
    private const double MinScore = 0.6;
    private const double MinLead = 0.1;
    private const double Unchanged = 0.98;
    private const int Neighbourhood = 3;

    // Every shift is first judged on few rows. Those that could still win are judged again on more.
    private const int CoarseRows = 16;
    private const int FineRows = 4;
    private const double CoarseError = 0.25;

    public static Shift Estimate(GrayFrame reference, GrayFrame current) => Estimate(new Detail(reference), new Detail(current));

    internal static Shift Estimate(Detail a, Detail b)
    {
        if (a.Width != b.Width || a.Height != b.Height)
        {
            return default;
        }

        // An unchanged page of repeating rows also fits at other shifts, so this comes before the search.
        if (Score(a, b, 0, 0, 1) >= Unchanged)
        {
            return new(0, 0, true);
        }

        var maxDy = (int)(a.Height * (1 - MinOverlap));
        var maxDx = (int)(a.Width * (1 - MinOverlap));
        var tried = new List<Candidate>(2 * (maxDx + maxDy + 1));
        for (var dy = -maxDy; dy <= maxDy; dy++)
        {
            tried.Add(new(0, dy, Score(a, b, 0, dy, CoarseRows)));
        }

        for (var dx = -maxDx; dx <= maxDx; dx++)
        {
            tried.Add(new(dx, 0, Score(a, b, dx, 0, CoarseRows)));
        }

        var bar = tried.Max(t => t.Score) - CoarseError;
        var close = tried.Where(t => t.Score >= bar).Select(t => t with { Score = Score(a, b, t.Dx, t.Dy, FineRows) }).ToList();
        var best = close.MaxBy(t => t.Score);
        var next = close.Where(t => Math.Abs(t.Dx - best.Dx) > Neighbourhood || Math.Abs(t.Dy - best.Dy) > Neighbourhood)
            .Select(t => t.Score).DefaultIfEmpty(0).Max();
        return best.Score - next >= MinLead && Score(a, b, best.Dx, best.Dy, 1) >= MinScore ? new(best.Dx, best.Dy, true) : default;
    }

    /// <summary>The share of detailed pixels that agree at this shift, or 0 when there are too few to tell.</summary>
    private static double Score(Detail a, Detail b, int dx, int dy, int rowStep)
    {
        var fromX = Math.Max(0, -dx);
        var columns = a.Width - Math.Abs(dx);
        var toY = a.Height - Math.Max(0, dy);
        long counted = 0, same = 0;
        for (var y = Math.Max(0, -dy); y < toY; y += rowStep)
        {
            var rowA = (y * a.Width) + fromX;
            var rowB = ((y + dy) * a.Width) + fromX + dx;
            CompareRow(
                a.Pixels.AsSpan(rowA, columns), b.Pixels.AsSpan(rowB, columns),
                a.Detailed.AsSpan(rowA, columns), b.Detailed.AsSpan(rowB, columns),
                a.Usable.AsSpan(rowA, columns), b.Usable.AsSpan(rowB, columns),
                ref counted, ref same);
        }

        return counted * rowStep >= MinPixels ? (double)same / counted : 0;
    }

    // Run fast from the first call; otherwise the first scroll of the day would lag.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void CompareRow(
        ReadOnlySpan<byte> a, ReadOnlySpan<byte> b,
        ReadOnlySpan<byte> detailA, ReadOnlySpan<byte> detailB,
        ReadOnlySpan<byte> usableA, ReadOnlySpan<byte> usableB,
        ref long counted, ref long same)
    {
        var limit = new Vector<byte>(SameLevels);
        var x = 0;
        while (x <= a.Length - Vector<byte>.Count)
        {
            // Each byte of a tally can count to 255 before it is added up.
            var countedTally = Vector<byte>.Zero;
            var sameTally = Vector<byte>.Zero;
            for (var i = 0; i < byte.MaxValue && x <= a.Length - Vector<byte>.Count; i++, x += Vector<byte>.Count)
            {
                var va = Load(a, x);
                var vb = Load(b, x);
                var counts = (Load(detailA, x) | Load(detailB, x)) & Load(usableA, x) & Load(usableB, x);
                countedTally -= counts;
                sameTally -= Vector.LessThanOrEqual(Vector.Max(va, vb) - Vector.Min(va, vb), limit) & counts;
            }

            counted += Total(countedTally);
            same += Total(sameTally);
        }

        for (; x < a.Length; x++)
        {
            if (((detailA[x] | detailB[x]) & usableA[x] & usableB[x]) != 0)
            {
                counted++;
                same += Math.Abs(a[x] - b[x]) <= SameLevels ? 1 : 0;
            }
        }
    }

    private static Vector<byte> Load(ReadOnlySpan<byte> from, int at) =>
        Vector.LoadUnsafe(ref MemoryMarshal.GetReference(from), (nuint)at);

    private static long Total(Vector<byte> tally)
    {
        Vector.Widen(tally, out var low, out var high);
        return Vector.Sum(low + high);
    }

    private readonly record struct Candidate(int Dx, int Dy, double Score);

    /// <summary>A picture with its detailed and usable pixels marked, 255 for yes and 0 for no.</summary>
    internal sealed class Detail
    {
        public Detail(GrayFrame frame)
        {
            (Width, Height, Pixels) = (frame.Width, frame.Height, frame.Pixels);
            Detailed = new byte[Pixels.Length];
            Usable = new byte[Pixels.Length];
            for (var y = 0; y < Height; y++)
            {
                var row = Pixels.AsSpan(y * Width, Width);
                var marks = Detailed.AsSpan(y * Width, Width);
                MarkDifferences(row[1..], row[..^1], marks[1..]);
                MarkDifferences(row[1..], row[..^1], marks[..^1]);
                if (y > 0)
                {
                    var above = Pixels.AsSpan((y - 1) * Width, Width);
                    MarkDifferences(row, above, marks);
                    MarkDifferences(row, above, Detailed.AsSpan((y - 1) * Width, Width));
                }
            }

            if (frame.Ignore is { } ignore)
            {
                for (var i = 0; i < ignore.Length; i++)
                {
                    Usable[i] = ignore[i] ? (byte)0 : (byte)255;
                }
            }
            else
            {
                Array.Fill(Usable, (byte)255);
            }
        }

        public int Width { get; }

        public int Height { get; }

        public byte[] Pixels { get; }

        public byte[] Detailed { get; }

        public byte[] Usable { get; }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static void MarkDifferences(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, Span<byte> marks)
        {
            var limit = new Vector<byte>(ContrastLevels);
            var x = 0;
            for (; x <= a.Length - Vector<byte>.Count; x += Vector<byte>.Count)
            {
                var (va, vb) = (Load(a, x), Load(b, x));
                (Load(marks, x) | Vector.GreaterThan(Vector.Max(va, vb) - Vector.Min(va, vb), limit)).CopyTo(marks[x..]);
            }

            for (; x < a.Length; x++)
            {
                if (Math.Abs(a[x] - b[x]) > ContrastLevels)
                {
                    marks[x] = 255;
                }
            }
        }
    }
}
