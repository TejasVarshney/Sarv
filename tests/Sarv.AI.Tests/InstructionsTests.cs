using System.Text.RegularExpressions;
using Sarv.AI.Tutoring;
using Sarv.Core.Boards;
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
            foreach (var text in Both(Grade9 with { Level = level, Language = language }))
            {
                Assert.Contains("1568x980", text);
                Assert.DoesNotContain("{{", text);
                Assert.DoesNotContain("Only for", text);
                Assert.DoesNotContain("---", text);
                Assert.DoesNotContain("description:", text);
            }
        }
    }

    [Fact]
    public void The_screen_names_no_block_model_or_quiz()
    {
        var text = ScreenSkills();
        var others = Commands("Board").Except(["board"]).Concat(Commands("Models and simulations")).Concat(Commands("Quizzes")).ToList();
        Assert.Contains("model2d", others);
        Assert.Contains("steps", others);
        Assert.All(others, name => Assert.DoesNotContain($"\"{name}\"", text));
        Assert.DoesNotMatch(new Regex(@"\b(quiz|quizzes|3D|simulations?)\b", RegexOptions.IgnoreCase), text);
    }

    [Fact]
    public void Every_screen_command_of_the_format_is_named()
    {
        var text = Instructions.For(Grade9, 1568, 980);
        var commands = Commands("Speech").Concat(Commands("Screen")).ToList();
        Assert.Equal(10, commands.Count);
        Assert.All(commands, name => Assert.Contains($"{{\"{name}\":", text));
    }

    [Fact]
    public void Screen_instructions_say_when_to_open_the_board()
    {
        var text = Instructions.For(Grade9, 1568, 980);
        Assert.Contains("{\"board\":\"open\"}", text);
        Assert.Contains("{\"board\":\"offer\"}", text);
    }

    /// <summary>Without it, an AI plans all of the answer first, and the student waits four times as long.</summary>
    [Fact]
    public void Both_say_to_begin_at_once() => Assert.All(Both(Grade9), text => Assert.Contains("Begin at once", text));

    [Fact]
    public void Every_block_of_the_format_is_named_for_the_board()
    {
        var text = Instructions.ForBoard(Grade9, 1568, 980);
        Assert.All(Commands("Speech").Concat(Commands("Board")).Except(["board"]), name => Assert.Contains($"{{\"{name}\":", text));
    }

    /// <summary>A shape outside a sketch would be drawn nowhere.</summary>
    [Theory]
    [MemberData(nameof(Levels))]
    public void Board_instructions_hold_board_commands_only(Level level)
    {
        var text = Instructions.ForBoard(Grade9 with { Level = level }, 1568, 980);
        var outside = string.Join('\n', Regex.Replace(text, @"\n## Inside a sketch\n.*?(?=\n## )", "", RegexOptions.Singleline)
            .Split('\n').Where(line => !line.StartsWith("{\"sketch\":", StringComparison.Ordinal)));
        Assert.True(outside.Length < text.Length);
        Assert.All(Commands("Screen").Except(["label"]), name => Assert.DoesNotContain($"\"{name}\"", outside));
        Assert.All(Commands("Models and simulations").Concat(Commands("Quizzes")).Append("board"), name => Assert.DoesNotContain($"\"{name}\"", text));
        Assert.DoesNotMatch(
            new Regex(@"\b(quiz|quizzes|3D|models?|simulations?)\b", RegexOptions.IgnoreCase),
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "skills", "board-notes", "SKILL.md")));
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void Board_instructions_stay_under_1700_words(Level level) => Assert.All(
        Enum.GetValues<AnswerLanguage>(),
        language => Assert.InRange(Words(Instructions.ForBoard(Grade9 with { Level = level, Language = language }, 1568, 980)), 1, 1699));

    [Fact]
    public void Preferences_reach_both()
    {
        Assert.All(Both(Grade9 with { Preferences = ["short notes", "examples from cricket"] }), text => Assert.Contains("\n- short notes\n- examples from cricket", text));
        Assert.All(Both(Grade9), text => Assert.DoesNotContain("What this student always wants", text));
    }

    /// <summary>Told only that the student asked for it, the AI spoke of a ball and never of cricket.</summary>
    [Fact]
    public void A_wish_is_to_be_followed_by_its_name_and_in_short_answers_too() => Assert.All(
        Both(Grade9 with { Preferences = ["short notes"] }), text =>
        {
            Assert.Contains("in every answer where it fits, also a short one", text);
            Assert.Contains("name that field", text);
            Assert.Contains("the worked example is set there", text);
            Assert.Contains("nothing about the format of the lines", text);
            Assert.DoesNotContain("the output", text[text.IndexOf("# What this student always wants", StringComparison.Ordinal)..]);
        });

    /// <summary>Somebody who only wished for short notes would get it too.</summary>
    [Fact]
    public void No_theme_is_named_that_the_student_did_not_name() => Assert.All(
        Both(Grade9 with { Preferences = ["short notes"] }),
        text => Assert.DoesNotMatch("(?i)cricket|football|batters", text));

    /// <summary>Ten of the usual length. What the student writes is not counted among our words.</summary>
    [Fact]
    public void With_wishes_the_board_still_has_under_1700_words_of_ours()
    {
        string[] wishes = [.. Enumerable.Range(1, 10).Select(i => $"wish {i}")];
        Assert.All(Enum.GetValues<Level>(), level => Assert.All(Enum.GetValues<AnswerLanguage>(), language => Assert.InRange(
            Words(Instructions.ForBoard(Grade9 with { Level = level, Language = language, Preferences = wishes }, 1568, 980)) - (3 * wishes.Length), 1, 1699)));
    }

    /// <summary>A lesson on the board is longer than an answer on the screen.</summary>
    [Fact]
    public void The_count_of_lines_for_small_children_is_for_the_screen_only()
    {
        var both = Both(Grade9 with { Level = Level.Grade1 });
        Assert.Contains("At most 12 lines", both[0]);
        Assert.DoesNotContain("12 lines", both[1]);
        Assert.Contains("everyday life", both[1]);
    }

    [Fact]
    public void The_board_speaks_the_chosen_language_too()
    {
        Assert.Contains("Speak and write in Hindi", Instructions.ForBoard(Grade9 with { Language = AnswerLanguage.Hindi }, 1568, 980));
        Assert.DoesNotContain("Speak and write in Hindi", Instructions.ForBoard(Grade9 with { Language = AnswerLanguage.English }, 1568, 980));
    }

    /// <summary>The example is what an AI follows most, so it keeps the rules of the text around it.</summary>
    [Fact]
    public void The_boards_example_keeps_its_own_rules()
    {
        var parser = new ScriptParser();
        var commands = Instructions.ForBoard(Grade9 with { Level = Level.PhD }, 1568, 980)
            .Split('\n').Where(line => line.StartsWith('{')).SelectMany(line => parser.Feed(line + "\n")).ToList();
        Assert.Empty(parser.Skipped);
        Assert.All(commands, c => Assert.True(c is Say or Change or Prefer || Blackboard.IsBlock(c), c.ToString()));
        Assert.InRange(commands.Count(Blackboard.IsBlock), 10, 22);
        Assert.All(commands.OfType<BoardText>(), t => Assert.InRange(Words(t.Text), 1, 14));
        Assert.Contains(commands.OfType<Sketch>(), s => s.Commands.Count >= 12);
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
        Assert.InRange(Words(ScreenSkills()), 1, 1499);

    [Fact]
    public void No_age_or_name_is_in_it()
    {
        var texts = Enum.GetValues<AgeBand>().SelectMany(age => Both(Grade9 with { Age = age })).Distinct().ToList();
        Assert.Equal(2, texts.Count);
        var text = string.Join('\n', texts);
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(new Regex(@"\b(1[0-9] years|years old|under 1[0-9]|\w+@\w+)", RegexOptions.IgnoreCase), text);
    }

    /// <summary>The design names the parts that every skill has.</summary>
    [Fact]
    public void Every_skill_has_the_parts_the_design_names()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "skills"), "SKILL.md", SearchOption.AllDirectories);
        Assert.Equal(["board-notes", "level", "screen-annotate", "tutor"], files.Select(f => Path.GetFileName(Path.GetDirectoryName(f)!)).Order());
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.StartsWith($"---\nname: {Path.GetFileName(Path.GetDirectoryName(file))}\ndescription: Use when ", text.ReplaceLineEndings("\n"));
            Assert.All(["Must include", "Avoid", "Output", "Example", "Before you send"], part => Assert.Contains(part, text));
        }
    }

    private static string[] Both(SarvSettings settings) => [Instructions.For(settings, 1568, 980), Instructions.ForBoard(settings, 1568, 980)];

    private static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static string ScreenSkills() => string.Join('\n', new[] { "tutor", "screen-annotate", "level" }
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
