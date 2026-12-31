using System.Globalization;

namespace Sarv.Ink;

/// <summary>Splits text into the pieces a hand would write one at a time.</summary>
public static class TextReveal
{
    private const char Virama = '\u094D';
    private const char Joiner = '\u200D';

    /// <summary>
    /// Letters in Latin, whole syllables in Devanagari: a virama joins its letter to the next, and showing them
    /// apart would show shapes that are not in the finished word.
    /// </summary>
    public static IReadOnlyList<string> Units(string text)
    {
        var units = new List<string>();
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            if (units.Count > 0 && units[^1].TrimEnd(Joiner).EndsWith(Virama) && !string.IsNullOrWhiteSpace(element))
            {
                units[^1] += element;
            }
            else
            {
                units.Add(element);
            }
        }

        return units;
    }
}
