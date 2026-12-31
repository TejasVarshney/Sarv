using Sarv.Core.Geometry;

namespace Sarv.Proof.Pictures;

/// <param name="Names">Words, in English and Hindi, by which an answer may call the part.</param>
/// <param name="Places">Where it is. Any one of them is a right answer.</param>
/// <param name="IsLayer">A thin outer layer, such as a cell wall. Touching its edge is enough.</param>
internal sealed record Part(string[] Names, RectD[] Places, bool IsLayer = false);

/// <param name="Expected">The first names of the parts that answer it. Marking any one of them does.</param>
internal sealed record Ask(string Text, params string[] Expected);

/// <summary>A picture whose parts are at known places, and three questions about it.</summary>
internal sealed record TestCase(string Name, Action<Canvas, Parts> Draw, params Ask[] Asks)
{
    public const int Width = 1920;
    public const int Height = 1200;
}

/// <summary>The parts of one picture, taken down while it is drawn.</summary>
internal sealed class Parts
{
    /// <summary>
    /// A mark drawn around letters or a small thing has to stay clear of it to be seen, so a frame with this much
    /// room is right too.
    /// </summary>
    private const double Room = 12;

    public List<Part> All { get; } = [];

    public RectD Add(RectD place, params string[] names)
    {
        All.Add(new(names, [place]));
        return place;
    }

    /// <summary>For text, and for things under 40 pixels.</summary>
    public RectD Small(RectD place, params string[] names)
    {
        All.Add(new(names, [place, place.Inflate(Room)]));
        return place;
    }

    public void Any(RectD[] places, params string[] names) => All.Add(new(names, places));

    /// <summary>For text that stands in a cell or a row of its own, where marking either is right.</summary>
    public void TextIn(RectD text, RectD around, params string[] names) => All.Add(new(names, [text, text.Inflate(Room), around]));
}
