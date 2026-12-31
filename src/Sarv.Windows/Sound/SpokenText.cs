using System.Text.RegularExpressions;

namespace Sarv.Windows.Sound;

/// <summary>Turns signs that voices leave out or stumble over into words, in the language of the sentence.</summary>
internal static partial class SpokenText
{
    private const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹";
    private const char Lowest = '₀';

    public static string For(string text)
    {
        var words = VoiceChoice.IsHindi(text) ? Words.Hindi : Words.English;
        text = Formula().Replace(text, m => Spell(m.Value));
        text = RaisedSigns().Replace(text, m => Spaced(text, m, Power(m.Value, words)));
        text = Arrow().Replace(text, m => Spaced(text, m, words.Gives));
        return Celsius().Replace(text, m => Spaced(text, m, words.Celsius));
    }

    /// <summary>A word with small digits below the line, such as C₆H₁₂O₆.</summary>
    [GeneratedRegex("[A-Za-z₀-₉]*[₀-₉][A-Za-z₀-₉]*")]
    private static partial Regex Formula();

    [GeneratedRegex("[⁰¹²³⁴-⁹⁺⁻]+")]
    private static partial Regex RaisedSigns();

    [GeneratedRegex(@"\s*→\s*")]
    private static partial Regex Arrow();

    [GeneratedRegex(@"\s*(°\s?C\b|℃)")]
    private static partial Regex Celsius();

    /// <summary>The parts one by one: a capital letter begins an element, and a number stands alone.</summary>
    private static string Spell(string formula)
    {
        var said = new System.Text.StringBuilder();
        for (var i = 0; i < formula.Length; i++)
        {
            var isDigit = IsLow(formula[i]);
            if (i > 0 && (char.IsUpper(formula[i]) || isDigit != IsLow(formula[i - 1])))
            {
                said.Append(' ');
            }

            said.Append(isDigit ? (char)(formula[i] - Lowest + '0') : formula[i]);
        }

        return said.ToString();

        static bool IsLow(char c) => c is >= '₀' and <= '₉';
    }

    private static string Power(string raised, Words words)
    {
        var number = string.Concat(raised.Where(Raised.Contains).Select(c => Raised.IndexOf(c, StringComparison.Ordinal)));
        return raised switch
        {
            "²" => words.Squared,
            "³" => words.Cubed,
            [.., '⁺'] => $"{number} {words.Plus}".Trim(),
            [.., '⁻'] => $"{number} {words.Minus}".Trim(),
            ['⁻', ..] => $"{words.ToThePower} {words.Minus} {number}",
            _ => $"{words.ToThePower} {number}",
        };
    }

    /// <summary>With a space on each side, except where the sentence has one already or a mark such as a comma follows.</summary>
    private static string Spaced(string text, Match at, string words)
    {
        var end = at.Index + at.Length;
        return (at.Index > 0 && !char.IsWhiteSpace(text[at.Index - 1]) ? " " : "") + words + (end < text.Length && char.IsLetterOrDigit(text[end]) ? " " : "");
    }

    private sealed record Words(string Squared, string Cubed, string ToThePower, string Plus, string Minus, string Gives, string Celsius)
    {
        public static readonly Words English = new("squared", "cubed", "to the power", "plus", "minus", "gives", "degrees Celsius");
        public static readonly Words Hindi = new("का वर्ग", "का घन", "की घात", "प्लस", "माइनस", "से", "डिग्री सेल्सियस");
    }
}
