using System.Text.RegularExpressions;
using Sarv.Core.Geometry;

namespace Sarv.Windows.Seeing;

/// <summary>Finds the thing the AI means by a name, among the things Windows knows the names of.</summary>
internal static partial class NameMatch
{
    private const double LargestShare = 0.6;

    private static readonly string[] KindsOfThings = ["button", "menu", "icon", "tab", "link", "box", "field"];

    /// <summary>The number of the best one, or null. The same name wins over one that only starts with it; then the nearest wins.</summary>
    /// <param name="window">Something that fills most of the window is not what is meant.</param>
    public static int? Best(string asked, RectD near, RectD window, IReadOnlyList<(string Name, RectD Bounds)> found)
    {
        var whole = Plain(asked);
        var bare = WithoutKind(whole);
        if (bare.Length == 0)
        {
            return null;
        }

        return found
            .Select((thing, index) => (index, thing.Bounds, Name: Plain(thing.Name)))
            .Where(t => t.Name.StartsWith(bare, StringComparison.Ordinal)
                && t.Bounds is { Width: > 0, Height: > 0 }
                && t.Bounds.Width * t.Bounds.Height <= LargestShare * window.Width * window.Height)
            .OrderBy(t => t.Name == whole || t.Name == bare ? 0 : 1)
            .ThenBy(t => Distance(t.Bounds, near))
            .Select(t => (int?)t.index)
            .FirstOrDefault();
    }

    /// <summary>A word that every matching name must have in it, so that Windows need not list everything.</summary>
    public static string WordToLookFor(string asked) => WithoutKind(Plain(asked)).Split(' ').MaxBy(w => w.Length) ?? "";

    /// <summary>Menus mark a letter with &amp;, and end in dots when a window follows.</summary>
    private static string Plain(string name) =>
        Spaces().Replace(name.Replace("&", "", StringComparison.Ordinal), " ").Trim().TrimEnd('…', '.').TrimEnd().ToLowerInvariant();

    /// <summary>"Save button" is called Save. A thing that is only called Menu keeps its name.</summary>
    private static string WithoutKind(string name)
    {
        var bare = string.Join(' ', name.Split(' ').Where(w => !KindsOfThings.Contains(w)));
        return bare.Length > 0 ? bare : name;
    }

    private static double Distance(RectD a, RectD b) =>
        Math.Pow(a.X + (a.Width / 2) - b.X - (b.Width / 2), 2) + Math.Pow(a.Y + (a.Height / 2) - b.Y - (b.Height / 2), 2);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
