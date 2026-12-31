using System.Globalization;
using Sarv.Core.Teaching;

namespace Sarv.Core.Boards;

/// <summary>Recognises a question that asks for more than fits on the screen, so that the board can open at once.</summary>
public static class DepthWish
{
    // As padded words, so that a part of a word never counts.
    private static readonly string[] Phrases =
    [
        .. new[]
        {
            "in depth", "go deeper", "teach me this properly", "in detail", "step by step in depth", "make notes", "open the board",
            "विस्तार से", "नोट्स बनाओ", "ब्लैकबोर्ड", "gehrai se", "notes banao",
        }.Select(Words),
    ];

    public static bool IsIn(string question) => Words(question) is var words && Phrases.Any(p => words.Contains(p, StringComparison.Ordinal));

    /// <summary>Plain text without any punctuation, with a space before and after every word. Hindi's vowel signs are marks.</summary>
    private static string Words(string text)
    {
        var letters = SpokenCommand.Plain(text).Select(c => char.IsLetterOrDigit(c) || IsMark(c) ? c : ' ');
        return $" {string.Join(' ', string.Concat(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries))} ";
    }

    private static bool IsMark(char c) => char.GetUnicodeCategory(c) is
        UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
}
