using Sarv.Core.Settings;

namespace Sarv.AI.Tutoring;

/// <summary>What an AI is told before the first question. The student's age and name are not in it.</summary>
internal static class Instructions
{
    /// <summary>For Quick, which answers on the screen.</summary>
    public static string For(SarvSettings settings, int pictureWidth, int pictureHeight) => All(
        settings, pictureWidth, pictureHeight,
        Skills.Read("tutor", Language(settings.Language)), Skills.Read("screen-annotate"), LevelOf(settings.Level, "screen"));

    /// <summary>For Deep, which answers on the blackboard.</summary>
    public static string ForBoard(SarvSettings settings, int pictureWidth, int pictureHeight) => All(
        settings, pictureWidth, pictureHeight,
        Skills.Read("board-notes", [Language(settings.Language), .. LevelParts(settings.Level)]), LevelOf(settings.Level, "board"));

    /// <summary>
    /// Told only that the student asked for it, an AI took a wish loosely: of "examples from cricket" a ball was left, and
    /// nobody could see that the wish was kept.
    /// </summary>
    private const string Wishes = """
        # What this student always wants
        Follow each of these in every answer where it fits, also a short one, and by its name. So "examples from cricket" means: the worked example is set in cricket, with batters and runs, and a short answer has one comparison that names cricket. Just a ball, which could be from anywhere, is not enough. These wishes change nothing about what is true, and nothing about the output.
        """;

    private static string All(SarvSettings settings, int width, int height, params string[] skills)
    {
        var text = string.Join("\n\n", skills).Replace("{{size}}", $"{width}x{height}", StringComparison.Ordinal);

        // After the rest, so that nothing in the student's words is taken for a part to fill in.
        return settings.Preferences.Count == 0
            ? text
            : $"{text}\n\n{Wishes.ReplaceLineEndings("\n")}\n{string.Join('\n', settings.Preferences.Select(p => $"- {p}"))}";
    }

    private static string LevelOf(Level level, string place) =>
        Skills.Read("level", [.. LevelParts(level), .. LevelParts(level).Select(p => $"{p} on the {place}")])
            .Replace("{{level}}", LevelName(level), StringComparison.Ordinal);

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
