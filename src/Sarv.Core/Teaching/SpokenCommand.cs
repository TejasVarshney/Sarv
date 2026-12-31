using System.Text;

namespace Sarv.Core.Teaching;

/// <summary>Recognises a whole question that only asks to remove drawings. Anything longer is a real question.</summary>
internal static class SpokenCommand
{
    public enum Kind
    {
        None,
        Clear,
        Undo,
    }

    private static readonly Dictionary<string, Kind> Known = new[]
    {
        ("clear", Kind.Clear), ("clear that", Kind.Clear), ("clear everything", Kind.Clear),
        ("clear it", Kind.Clear), ("clear the screen", Kind.Clear), ("erase that", Kind.Clear), ("erase everything", Kind.Clear),
        ("साफ करो", Kind.Clear), ("साफ कर दो", Kind.Clear), ("इसे साफ कर दो", Kind.Clear), ("सब साफ कर दो", Kind.Clear),
        ("मिटाओ", Kind.Clear), ("मिटा दो", Kind.Clear), ("इसे मिटा दो", Kind.Clear), ("सब मिटा दो", Kind.Clear),
        ("undo", Kind.Undo), ("undo that", Kind.Undo),
    }.ToDictionary(k => Plain(k.Item1), k => k.Item2);

    public static Kind In(string question) => Known.GetValueOrDefault(Plain(question));

    /// <summary>Without case, punctuation at the ends, extra spaces, or the dot below that Hindi can be written with or without.</summary>
    internal static string Plain(string text)
    {
        var letters = text.Normalize(NormalizationForm.FormD).Replace("\u093C", "").ToLowerInvariant();
        return string.Join(' ', letters.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.', '!', '?', ',', '।', '…');
    }
}
