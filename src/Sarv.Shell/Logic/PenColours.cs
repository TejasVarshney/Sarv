using System.Globalization;
using Sarv.Core.Settings;

namespace Sarv.Shell.Logic;

internal static class PenColours
{
    /// <summary>Colours that show on white pages and on dark ones.</summary>
    public static IReadOnlyList<(string Colour, Text Name)> All { get; } =
    [
        ("#FF3B6B", Text.PenPink),
        ("#DB6A12", Text.PenOrange),
        ("#A67C00", Text.PenGold),
        ("#1E9150", Text.PenGreen),
        ("#1F86E0", Text.PenBlue),
        ("#A35BEA", Text.PenViolet),
    ];

    /// <summary>As 0xRRGGBB. The settings can be changed by hand, so anything that is no colour gives the normal one.</summary>
    public static int Read(string saved) => Parse(saved) ?? Parse(new SarvSettings().PenColour)!.Value;

    private static int? Parse(string text) =>
        text.Length == 7 && text[0] == '#' && int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var colour)
            ? colour
            : null;
}
