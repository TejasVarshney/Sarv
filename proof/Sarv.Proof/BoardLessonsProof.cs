using System.Diagnostics;
using System.Text.Json;
using Sarv.AI.Tutoring;
using Sarv.Core.Ai;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Ink;
using Sarv.Proof.Pictures;

namespace Sarv.Proof;

/// <summary>
/// How good the notes are that an AI writes: four lessons, asked through the real tutor and drawn as the app draws them.
/// What can be counted is counted here. The rest is for a person who looks at the pictures.
/// </summary>
internal static class BoardLessonsProof
{
    private const int MostWordsFirst = 8;
    private const int MostWordsInNote = 14;
    private const int StrokesOfSketch = 12;

    private static readonly SizeD Page = new(1536, 960);
    private static readonly TimeSpan LongestFirst = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The picture is one of the picture set, or null for an empty page.</summary>
    private static readonly (string? Picture, string Question)[] Asks =
    [
        ("cell", "Explain photosynthesis in depth, starting from this cell."),
        ("circuit", "Teach me Ohm's law properly with this circuit, and make notes."),
        (null, "Explain eigenvalues and eigenvectors in depth."),
        (null, "प्रकाश संश्लेषण विस्तार से समझाओ"),
    ];

    private static string Answers => Directory.CreateDirectory(Path.Combine(OurPicture.Tools, "scratch", "board-lessons")).FullName;

    private static string Pictures => Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(OurPicture.Tools)!, "artifacts", "pictures", "lessons")).FullName;

    /// <param name="name">Of the files for the answers and pictures, without their number and ending.</param>
    public static async Task<int> Run(string connectionId, string model, Level level, string name)
    {
        if (File.Exists(FileOf(name, 0)))
        {
            Console.WriteLine($"STOPPED: {FileOf(name, 0)} exists already. Choose another name.");
            return 1;
        }

        var pictures = Asks.Select(ask => PictureFor(ask.Picture)).ToList();
        var settings = new PictureSetProof.Fixed(new() { Age = AgeBand.Adult, Level = level, Quick = new(connectionId, model) });
        await Task.WhenAll(Asks.Select(async (ask, number) =>
        {
            var skipped = new List<string>();
            var lines = new List<string>();
            TimeSpan? first = null;
            string? failure = null;
            var clock = Stopwatch.StartNew();
            await using var tutor = new Tutor([PictureSetProof.Connection(connectionId)], settings, skipped.Add);
            try
            {
                await tutor.PrepareAsync(true, default);
                clock.Restart();
                await foreach (var command in tutor.AskAsync(new(ask.Question, false, pictures[number], [], [], new(Guid.NewGuid(), "", [], [])), default))
                {
                    first ??= clock.Elapsed;
                    lines.Add(ScriptWriter.Line(command));
                }
            }
            catch (AiException e)
            {
                failure = $"{e.Failure}: {e.Message}";
            }

            var answer = new Answer(ask.Question, lines, skipped, first?.TotalSeconds, clock.Elapsed.TotalSeconds, failure);
            await File.WriteAllTextAsync(FileOf(name, number), JsonSerializer.Serialize(answer, Plain));
        }));
        return Judge(name);
    }

    public static int Judge(string name)
    {
        var report = new Report();
        for (var i = 0; i < Asks.Length; i++)
        {
            var answer = JsonSerializer.Deserialize<Answer>(File.ReadAllText(FileOf(name, i)))!;
            var commands = Read(answer);
            Console.WriteLine($"\n{i + 1}. \"{answer.Question}\"");
            commands.ForEach(c => Console.WriteLine(c is Say say ? say.Text : $"    {ScriptWriter.Line(c)}"));
            Count(report, commands, answer);
            if (commands.Where(Blackboard.IsBlock).ToList() is { Count: > 0 } blocks)
            {
                Draw(blocks, Path.Combine(Pictures, $"{name}-{i + 1}.png"));
            }
        }

        Report.Info("pictures", Pictures);
        return report.ExitCode;
    }

    private static void Count(Report report, List<ScriptCommand> commands, Answer answer)
    {
        var blocks = commands.Where(Blackboard.IsBlock).ToList();
        var says = commands.OfType<Say>().Select(s => Words(s.Text)).ToList();
        var facts = commands.OfType<BoardText>().Count(t => t.Kind == BoardTextKind.Fact);
        var notes = Longest(commands.OfType<BoardText>().Where(t => t.Kind != BoardTextKind.Heading).Select(t => t.Text));
        var strokes = commands.OfType<Sketch>().Select(s => s.Commands.Count).ToList();
        var kinds = blocks.Select(b => b is BoardText text ? text.Kind.ToString() : b.GetType().Name).Distinct().ToList();

        // How many blocks come after each sentence.
        var turns = new List<int>();
        foreach (var command in commands)
        {
            if (command is Say)
            {
                turns.Add(0);
            }
            else if (turns.Count > 0)
            {
                turns[^1]++;
            }
        }

        report.Check("answered", answer.Failure is null, $"{answer.Failure ?? "whole"}, {answer.Seconds:F1} s");
        report.Check("first line", commands is [Say, ..] && says[0] <= MostWordsFirst && answer.FirstLine <= LongestFirst.TotalSeconds,
            $"{answer.FirstLine:F1} s, {says.FirstOrDefault()} words");
        report.Check("lines readable", answer.Skipped.Count == 0, $"{commands.Count} read, {answer.Skipped.Count} skipped {string.Join(" | ", answer.Skipped)}");
        report.Check("for the board only", commands.All(c => c is Say || Blackboard.IsBlock(c)), $"{blocks.Count} blocks and {says.Count} sentences of {commands.Count}");
        report.Check("heading first", blocks is [BoardText { Kind: BoardTextKind.Heading }, ..], blocks.FirstOrDefault()?.GetType().Name ?? "nothing");
        report.Check("blocks", blocks.Count is >= 10 and <= 22, $"{blocks.Count} of {kinds.Count} kinds: {string.Join(", ", kinds)}");
        report.Check("kinds", kinds.Count >= 5, $"{kinds.Count}");
        report.Check("turns", turns.All(t => t is >= 1 and <= 3), string.Join(" ", turns));
        report.Check("notes short", notes <= MostWordsInNote, $"longest {notes} words; longest sentence {says.DefaultIfEmpty().Max()}");
        Report.Info("longest others", $"formula note {Longest(commands.OfType<Formula>().Select(f => f.Note ?? ""))} words, meaning {Longest(commands.OfType<Definition>().Select(d => d.Meaning))}, step {Longest(commands.OfType<Steps>().SelectMany(s => s.Items))}");
        report.Check("sketch", strokes.Any(s => s >= StrokesOfSketch), $"strokes: {string.Join(", ", strokes)}");
        report.Check("worked example", commands.OfType<Steps>().Any(s => s.Items.Any(i => i.Any(char.IsDigit))), $"{commands.OfType<Steps>().Count()} steps");
        report.Check("idea and mistake", facts >= 2, $"{facts} facts");
    }

    private static void Draw(IReadOnlyList<ScriptCommand> contents, string file)
    {
        var blocks = contents.Select((c, i) => new BoardBlock($"b{i + 1}", default, Writer.Teacher, c)).ToList();
        var pages = 1;
        PictureFile.Save(file, 16, 16, context => pages = BlocksProof.Draw(context, blocks, Chalk.Dark, Page));
        PictureFile.Save(file, (int)Page.Width, (int)Page.Height * pages, context => BlocksProof.Draw(context, blocks, Chalk.Dark, Page, pages));
    }

    private static List<ScriptCommand> Read(Answer answer)
    {
        var parser = new ScriptParser();
        return [.. answer.Lines.SelectMany(line => parser.Feed(line + "\n"))];
    }

    private static Sarv.Core.Seeing.ScreenPicture PictureFor(string? name)
    {
        if (name is null)
        {
            var empty = Path.Combine(Answers, "empty-page.png");
            PictureFile.Save(empty, TestCase.Width, TestCase.Height, _ => { });
            return PictureSetProof.PictureOf(empty);
        }

        var index = Array.FindIndex(PictureSetProof.Set, t => t.Name == name);
        PictureSetProof.Make(PictureSetProof.Set[index], index);
        return PictureSetProof.PictureOf(PictureSetProof.Set[index], index);
    }

    private static int Longest(IEnumerable<string> texts) => texts.Select(Words).DefaultIfEmpty().Max();

    /// <summary>Signs that stand alone, such as =, are no words.</summary>
    private static int Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(word => word.Any(char.IsLetterOrDigit));

    private static string FileOf(string name, int number) => Path.Combine(Answers, $"{name}-{number + 1}.json");

    private sealed record Answer(
        string Question, IReadOnlyList<string> Lines, IReadOnlyList<string> Skipped, double? FirstLine, double Seconds, string? Failure);
}
