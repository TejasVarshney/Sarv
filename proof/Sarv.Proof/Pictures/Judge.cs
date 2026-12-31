using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Proof.Pictures;

internal enum Verdict
{
    Right,
    Wrong,

    /// <summary>It has no name we know, and is not on what was asked about. A person has to look.</summary>
    Unknown,
}

/// <summary>
/// Whether a mark is on what it names. The rule is that of <see cref="PlantCell.Marks"/>: the two overlap in at least
/// half of what they cover together. It was fixed before the first live question, and is the same in every round.
/// </summary>
internal static class Judge
{
    /// <summary>Circles, boxes and highlights are judged. The rest points or explains.</summary>
    public static (RectD Place, string? Label)? Mark(ScriptCommand command) => command switch
    {
        Circle c => (new(c.Center.X - c.Rx, c.Center.Y - c.Ry, 2 * c.Rx, 2 * c.Ry), c.Label ?? c.Target),
        Box b => (b.Rect, b.Label ?? b.Target),
        _ => null,
    };

    /// <param name="mark">In pixels of the picture as it was drawn.</param>
    public static (Verdict Verdict, Part? Part) Of(RectD mark, string? label, IReadOnlyList<Part> parts, Ask ask)
    {
        var expected = parts.Where(p => ask.Expected.Contains(p.Names[0])).ToList();
        if (label is not null && Named(label, parts) is { } named)
        {
            // Several things can have one name in an answer, such as "mistake"; what was asked about counts as well.
            var hit = Marks(named, mark) ? named : expected.FirstOrDefault(p => p.Names.Any(n => Has(label, n)) && Marks(p, mark));
            return (hit is null ? Verdict.Wrong : Verdict.Right, hit ?? named);
        }

        var asked = expected.FirstOrDefault(p => Marks(p, mark));
        return (asked is null ? Verdict.Unknown : Verdict.Right, asked);
    }

    public static bool Marks(Part part, RectD mark) => part.Places.Any(place =>
    {
        var shared = place.Intersect(mark);
        var (sharedArea, all) = (shared.Width * shared.Height, (place.Width * place.Height) + (mark.Width * mark.Height));
        return sharedArea / (all - sharedArea) >= 0.5 || (part.IsLayer && shared.Width > 0 && !Inside(place.Inflate(-60), mark));
    });

    /// <summary>The part with the longest name in the label, so that "nucleolus" is not taken for "nucleus".</summary>
    private static Part? Named(string label, IReadOnlyList<Part> parts) => parts
        .SelectMany(p => p.Names.Where(n => Has(label, n)).Select(n => (Part: p, n.Length)))
        .OrderByDescending(m => m.Length).Select(m => m.Part).FirstOrDefault();

    private static bool Has(string label, string name) => label.Contains(name, StringComparison.OrdinalIgnoreCase);

    private static bool Inside(RectD outer, RectD inner) =>
        inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;
}
