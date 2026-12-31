using Sarv.Core.Speaking;

namespace Sarv.Windows.Sound;

/// <summary>Which voice reads a sentence.</summary>
internal static class VoiceChoice
{
    /// <summary>The student's own choice for the language, else the best one installed. Null when none can read it.</summary>
    public static VoiceInfo? For(string text, IReadOnlyList<VoiceInfo> installed, SpeakingOptions options)
    {
        var (language, best, chosen) = IsHindi(text) ? ("hi", "hi-IN", options.HindiVoiceId) : ("en", "en-IN", options.EnglishVoiceId);
        var able = installed.Where(v => v.Language.Split('-')[0].Equals(language, StringComparison.OrdinalIgnoreCase)).ToList();
        return able.FirstOrDefault(v => v.Id == chosen)
            ?? able.FirstOrDefault(v => KokoroVoices.IsOne(v.Id))
            ?? able.FirstOrDefault(v => v.Language.Equals(best, StringComparison.OrdinalIgnoreCase))
            ?? able.FirstOrDefault();
    }

    /// <summary>One word in Hindi letters is enough: only a Hindi voice can read it, and it reads English words as well.</summary>
    public static bool IsHindi(string text) => text.Any(c => c is >= '\u0900' and <= '\u097F' && char.IsLetter(c));
}
