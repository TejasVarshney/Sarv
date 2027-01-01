using System.Text.RegularExpressions;
using Sarv.Core.Boards;

namespace Sarv.Board;

/// <summary>The names of files that are made from a board. Letters of every language stay as they are.</summary>
internal static partial class FileNames
{
    /// <summary>Without an ending. Nobody has looked whether it is taken.</summary>
    public static string Of(BoardState board, BoardWords words) =>
        Clean(board.Title) is { Length: > 0 } given ? given : Clean(words.Untitled(board.Made));

    /// <summary>Empty when nothing of it can be the name of a file.</summary>
    private static string Clean(string title)
    {
        var allowed = string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c));
        var name = string.Join(' ', allowed.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.');
        return Device().IsMatch(name) ? "" : name;
    }

    /// <summary>Names that Windows keeps for devices, whatever follows the dot.</summary>
    [GeneratedRegex(@"^(con|prn|aux|nul|com[\d¹²³]|lpt[\d¹²³])\s*(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Device();
}
