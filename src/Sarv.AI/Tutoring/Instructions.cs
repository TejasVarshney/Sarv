using Sarv.Core.Settings;

namespace Sarv.AI.Tutoring;

/// <summary>What the AI is told before the first question. The student's age and name are not in it.</summary>
internal static class Instructions
{
    public static string For(SarvSettings settings, int pictureWidth, int pictureHeight) => string.Join("\n\n",
        Skills.Read("tutor", Language(settings.Language)).Replace("{{size}}", $"{pictureWidth}x{pictureHeight}", StringComparison.Ordinal),
        Skills.Read("screen-annotate"),
        Skills.Read("level", LevelParts(settings.Level)).Replace("{{level}}", LevelName(settings.Level), StringComparison.Ordinal));

    private static string Language(AnswerLanguage language) => language switch
    {
        AnswerLanguage.English => "language: English",
        AnswerLanguage.Hindi => "language: Hindi",
        _ => "language: as asked",
    };

    private static string LevelName(Level level) => level switch
    {
        Level.College => "college",
        Level.PhD => "PhD",
        _ => $"grade {level - Level.Grade1 + 1}",
    };

    private static string[] LevelParts(Level level) => level switch
    {
        Level.College => ["college"],
        Level.PhD => ["PhD"],
        <= Level.Grade3 => ["grades 1 to 3", "all grades"],
        <= Level.Grade8 => ["grades 4 to 8", "all grades"],
        _ => ["grades 9 to 12", "all grades"],
    };
}
