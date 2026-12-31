using System.Text.RegularExpressions;
using Sarv.AI.Tutoring;
using Sarv.Core.Script;
using Sarv.Core.Settings;

namespace Sarv.AI.Tests;

public sealed partial class InstructionsTests
{
    private static readonly string Format = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "script-format.md"));
    private static readonly SarvSettings Grade9 = new();

    /// <summary>A few words that only one level has.</summary>
    private static readonly Dictionary<string, Level[]> OnlyIn = new()
    {
        ["everyday life"] = [Level.Grade1, Level.Grade2, Level.Grade3],
        ["simple formulas"] = [Level.Grade4, Level.Grade5, Level.Grade6, Level.Grade7, Level.Grade8],
        ["mistakes in exams"] = [Level.Grade9, Level.Grade10, Level.Grade11, Level.Grade12],
        ["Derive"] = [Level.College],
        ["open questions"] = [Level.PhD],
    };

    public static TheoryData<Level> Levels => new(Enum.GetValues<Level>());

    [Theory]
    [MemberData(nameof(Levels))]
    public void Only_the_students_level_is_included(Level level)
    {
        var text = Instructions.For(Grade9 with { Level = level }, 1568, 980);
        Assert.All(OnlyIn, words => Assert.Equal(words.Value.Contains(level), text.Contains(words.Key, StringComparison.Ordinal)));
        Assert.Contains($"level is {level switch { Level.College => "college", Level.PhD => "PhD", _ => $"grade {(int)level + 1}" }}.", text);
        Assert.Equal(level <= Level.Grade12, text.Contains("suitable for a school student", StringComparison.Ordinal));

        // A student under 18 can choose any level, and saying so would tell the age. So everybody gets this.
        Assert.Contains("an adult they trust", text);
    }

    [Fact]
    public void Only_the_chosen_language_is_included()
    {
        string With(AnswerLanguage language) => Instructions.For(Grade9 with { Language = language }, 1568, 980);
        Assert.Contains("in the language of the question", With(AnswerLanguage.AsAsked));
        Assert.Contains("Speak and write in English", With(AnswerLanguage.English));
        Assert.Contains("Speak and write in Hindi", With(AnswerLanguage.Hindi));
        Assert.DoesNotContain("in the language of the question", With(AnswerLanguage.Hindi));
        Assert.DoesNotContain("Speak and write in Hindi", With(AnswerLanguage.English));
    }

    [Fact]
    public void The_picture_size_is_in_it() => Assert.Contains("1568x980", Instructions.For(Grade9, 1568, 980));

    [Theory]
    [MemberData(nameof(Levels))]
    public void Nothing_is_left_to_fill_in(Level level)
    {
        foreach (var language in Enum.GetValues<AnswerLanguage>())
        {
            var text = Instructions.For(Grade9 with { Level = level, Language = language }, 1568, 980);
            Assert.DoesNotContain("{{", text);
            Assert.DoesNotContain("Only for", text);
            Assert.DoesNotContain("---", text);
            Assert.DoesNotContain("description:", text);
        }
    }

    [Fact]
    public void No_board_model_or_quiz_command_is_named()
    {
        var text = AllSkills();
        var others = Commands("Board").Concat(Commands("Models and simulations")).Concat(Commands("Quizzes")).ToList();
        Assert.Contains("model2d", others);
        Assert.Contains("steps", others);
        Assert.All(others, name => Assert.DoesNotContain($"\"{name}\"", text));
        Assert.DoesNotMatch(new Regex(@"\b(blackboard|board|quiz|quizzes|3D|simulations?)\b", RegexOptions.IgnoreCase), text);
    }

    [Fact]
    public void Every_screen_command_of_the_format_is_named()
    {
        var text = Instructions.For(Grade9, 1568, 980);
        var commands = Commands("Speech").Concat(Commands("Screen")).ToList();
        Assert.Equal(10, commands.Count);
        Assert.All(commands, name => Assert.Contains($"{{\"{name}\":", text));
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void Every_example_line_can_be_read_by_the_parser(Level level)
    {
        var examples = Instructions.For(Grade9 with { Level = level }, 1568, 980)
            .Split('\n').Where(line => line.StartsWith('{')).ToList();
        Assert.True(examples.Count >= 10, $"Only {examples.Count} examples.");
        foreach (var example in examples)
        {
            var parser = new ScriptParser();
            Assert.Single(parser.Feed(example + "\n"));
            Assert.Empty(parser.Skipped);
        }
    }

    /// <summary>Every word delays the first line of an answer.</summary>
    [Fact]
    public void It_stays_under_1500_words() =>
        Assert.InRange(AllSkills().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length, 1, 1499);

    [Fact]
    public void No_age_or_name_is_in_it()
    {
        var texts = Enum.GetValues<AgeBand>().Select(age => Instructions.For(Grade9 with { Age = age }, 1568, 980)).Distinct();
        var text = Assert.Single(texts);
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(new Regex(@"\b(1[0-9] years|years old|under 1[0-9]|\w+@\w+)", RegexOptions.IgnoreCase), text);
    }

    /// <summary>The design names the parts that every skill has.</summary>
    [Fact]
    public void Every_skill_has_the_parts_the_design_names()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "skills"), "SKILL.md", SearchOption.AllDirectories);
        Assert.Equal(["level", "screen-annotate", "tutor"], files.Select(f => Path.GetFileName(Path.GetDirectoryName(f)!)).Order());
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.StartsWith($"---\nname: {Path.GetFileName(Path.GetDirectoryName(file))}\ndescription: Use when ", text.ReplaceLineEndings("\n"));
            Assert.All(["Must include", "Avoid", "Output", "Example", "Before you send"], part => Assert.Contains(part, text));
        }
    }

    private static string AllSkills() => string.Join('\n', new[] { "tutor", "screen-annotate", "level" }
        .Select(name => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "skills", name, "SKILL.md"))));

    /// <summary>The names in the first column of one table of the format's description.</summary>
    private static IReadOnlyList<string> Commands(string section)
    {
        var part = Format.ReplaceLineEndings("\n").Split($"### {section}\n")[1].Split("\n#")[0];
        var names = part.Split('\n').Where(line => line.StartsWith("| `{")).Select(line => line.Split('|')[1])
            .SelectMany(cell => CommandName().Matches(cell)).Select(m => m.Groups[1].Value).ToList();
        if (part.Contains("`model2d`", StringComparison.Ordinal))
        {
            // These two are named in the text above the table only.
            names.AddRange(["model2d", "simulation"]);
        }

        Assert.NotEmpty(names);
        return names;
    }

    [GeneratedRegex("`\\{\"(\\w+)\":")]
    private static partial Regex CommandName();
}
