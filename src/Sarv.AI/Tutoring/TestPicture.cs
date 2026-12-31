using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.AI.Tutoring;

/// <summary>
/// The built-in picture for trying out an AI: a house with four parts to circle. The proof app draws it
/// (command test-picture).
/// </summary>
internal static class TestPicture
{
    public const int Width = 1000;
    public const int Height = 640;

    public const string Question = "Circle these four things, each with its name: the sun, the window, the door and the tree.";

    /// <summary>Each stands apart from the others, so a shape on one can never count for another.</summary>
    public static IReadOnlyList<(string Name, RectD Place)> Parts { get; } =
    [
        ("sun", new(820, 40, 120, 120)),
        ("window", new(470, 320, 110, 90)),
        ("door", new(320, 350, 90, 190)),
        ("tree", new(700, 230, 170, 310)),
    ];

    public static AiImage Image()
    {
        using var stream = typeof(TestPicture).Assembly.GetManifestResourceStream("test-picture.png")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return new(copy.ToArray(), Width, Height);
    }

    /// <summary>How many parts have a circle or box around them that fits.</summary>
    public static int Right(IEnumerable<ScriptCommand> answer)
    {
        var shapes = answer.Select(Place).OfType<RectD>().ToList();
        return Parts.Count(part => shapes.Any(shape => Fits(part.Place, shape)));
    }

    /// <summary>They overlap in at least half of what they cover together.</summary>
    private static bool Fits(RectD part, RectD shape)
    {
        var shared = part.Intersect(shape);
        var overlap = shared.Width * shared.Height;
        return overlap / ((part.Width * part.Height) + (shape.Width * shape.Height) - overlap) >= 0.5;
    }

    private static RectD? Place(ScriptCommand command) => command switch
    {
        Circle c => new RectD(c.Center.X - c.Rx, c.Center.Y - c.Ry, 2 * c.Rx, 2 * c.Ry),
        Box b => b.Rect,
        _ => null,
    };
}
