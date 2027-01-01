using System.Globalization;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;

namespace Sarv.Board;

/// <summary>A text that the student is writing, in a text box over the board.</summary>
public sealed class OpenText
{
    private static readonly string[] LineEnds = ["\r\n", "\r", "\n"];

    private readonly ScriptCommand _content;
    private readonly IReadOnlyList<string> _before;

    /// <param name="block">Null for a new note.</param>
    /// <param name="corner">Of the block, on the board.</param>
    /// <param name="content">What it is when the box opens. It stays of this kind.</param>
    internal OpenText(string? block, Pt corner, ScriptCommand content, TextPlace place)
    {
        (Block, Corner, _content, Place) = (block, corner, content, place);
        _before = block is null ? [] : content switch
        {
            BoardText text => Lines(text.Text),
            Definition definition => [InOne(definition.Term), InOne(definition.Meaning)],
            Steps steps => [.. steps.Items.Select(InOne)],
            _ => [],
        };
        Typed = string.Join('\n', _before);
    }

    /// <summary>The block it belongs to, or null for a new note.</summary>
    public string? Block { get; }

    /// <summary>Where its first letter is, on the board.</summary>
    public Pt At => new(Corner.X + Place.Left, Corner.Y + Place.Top);

    /// <summary>What stands in the box now. The box itself puts it here.</summary>
    public string Typed { get; set; }

    internal Pt Corner { get; }

    internal TextPlace Place { get; }

    /// <summary>What the block becomes. Null when nothing, or nothing new, was typed.</summary>
    internal ScriptCommand? Result
    {
        get
        {
            var lines = Lines(Typed);
            if (lines.Count == 0 || lines.SequenceEqual(_before))
            {
                return null;
            }

            return _content switch
            {
                BoardText text => text with { Text = string.Join('\n', lines) },

                // Without a second line, only the term was written anew.
                Definition definition => new Definition(lines[0], lines.Count > 1 ? string.Join(' ', lines.Skip(1)) : definition.Meaning),
                _ => new Steps(lines),
            };
        }
    }

    /// <summary>The same words in a box of their own, as they were left.</summary>
    /// <param name="corner">Where the block is by now.</param>
    internal OpenText Again(Pt corner) => new(Block, corner, _content, Place) { Typed = Typed };

    /// <summary>Those on which something can be seen. A text box ends its lines in another way than the board.</summary>
    private static List<string> Lines(string text) =>
        [.. text.Split(LineEnds, StringSplitOptions.TrimEntries).Where(line => line.EnumerateRunes().Any(r => System.Text.Rune.GetUnicodeCategory(r) is not
            (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)))];

    private static string InOne(string text) => string.Join(' ', Lines(text));
}
