using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Sarv.AI.ClaudeCode;
using Sarv.AI.Codex;
using Sarv.AI.Tutoring;
using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Proof.Pictures;

namespace Sarv.Proof;

/// <summary>
/// How well an AI points at things: sixty questions about twenty pictures that are drawn here, asked through the real
/// tutor. The answers go into a file first and are judged from there, so judging can be repeated without asking.
/// </summary>
internal static class PictureSetProof
{
    /// <summary>So many pictures are asked about at the same time. The times are measured under this load.</summary>
    private const int AtOnce = 3;

    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal static readonly TestCase[] Set = [.. Diagrams.All, .. MathsPictures.All, .. AppPictures.All, .. TextPictures.All, .. MapsAndCharts.All];

    private static string Folder => Path.Combine(OurPicture.Tools, "scratch", "picture-set");

    /// <summary>Writes every picture, and another with the true places marked, for a person to look at.</summary>
    public static int Draw()
    {
        foreach (var (test, i) in Set.Select((t, i) => (t, i)))
        {
            var parts = Make(test, i);
            PictureFile.Save(FileOf(test, i, "-marked"), TestCase.Width, TestCase.Height, context =>
            {
                using var canvas = new Canvas(context);
                Paint(test, context, canvas, new());
                foreach (var place in parts.SelectMany(p => p.Places.Take(1).Concat(p.Places.Skip(2))))
                {
                    canvas.Box(place.X, place.Y, place.Width, place.Height, null, "FF00C8", 2);
                }
            });
            var missing = test.Asks.SelectMany(a => a.Expected).Where(e => parts.All(p => p.Names[0] != e)).ToList();
            Report.Info(test.Name, $"{parts.Count} parts{(missing.Count > 0 ? $"; NOT DRAWN: {string.Join(", ", missing)}" : "")}");
        }

        var hindi = Set.SelectMany(t => t.Asks).Count(a => a.Text.Any(c => c is >= '\u0900' and <= '\u097F'));
        Report.Info("all", $"{Set.Length} pictures, {Set.Sum(t => t.Asks.Length)} questions, {hindi} in Hindi or mixed. In {Folder}");
        return 0;
    }

    /// <param name="name">Of the file for the answers, without its ending.</param>
    public static async Task<int> AskAll(string connectionId, string model, string name)
    {
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, $"{name}.jsonl");
        if (File.Exists(file))
        {
            Console.WriteLine($"STOPPED: {file} exists already. Choose another name.");
            return 1;
        }

        foreach (var (test, i) in Set.Select((t, i) => (t, i)))
        {
            Make(test, i);
        }

        using var stop = new CancellationTokenSource();
        var clock = Stopwatch.StartNew();
        var gate = new object();
        try
        {
            await Parallel.ForEachAsync(Set.Select((t, i) => (t, i)), new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = stop.Token }, async (one, ct) =>
            {
                await foreach (var answer in AskAbout(one.t, one.i, connectionId, model, ct))
                {
                    lock (gate)
                    {
                        File.AppendAllText(file, JsonSerializer.Serialize(answer, Plain) + "\n");
                    }

                    if (answer.Failure == nameof(AiFailure.UsageLimit) || answer.Failure == nameof(AiFailure.SignedOut))
                    {
                        Console.WriteLine($"STOPPED: {answer.Failure}. {answer.Why}");
                        await stop.CancelAsync();
                    }
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Said above. What came until then is still judged.
        }

        Report.Info("asked", $"{connectionId} {model}, {AtOnce} pictures at once, {clock.Elapsed.TotalSeconds:F0} s in all");
        return JudgeFile(name);
    }

    /// <summary>The same question about the plant cell at five levels, as text, for a person to judge the tone.</summary>
    public static async Task<int> Levels(string connectionId, string model)
    {
        const string Question = "What does this big blue part do, and why does the plant need it?";
        Make(Set[0], 0);
        var answers = await Task.WhenAll(new[] { Level.Grade2, Level.Grade6, Level.Grade10, Level.College, Level.PhD }.Select(async level =>
        {
            await using var tutor = new Tutor(
                [Connection(connectionId)], new Fixed(new() { Age = AgeBand.Adult, Level = level, Quick = new(connectionId, model) }));
            var lines = new List<string>();
            await foreach (var command in tutor.AskAsync(new(Question, false, PictureOf(Set[0], 0), [], []), default))
            {
                lines.Add(command is Say say ? say.Text : $"    [draws {ScriptWriter.Line(command)}]");
            }

            return (level, lines);
        }));

        Console.WriteLine($"\"{Question}\"");
        foreach (var (level, lines) in answers)
        {
            Console.WriteLine();
            Console.WriteLine(level);
            lines.ForEach(Console.WriteLine);
        }

        return 0;
    }

    /// <summary>For a person to judge how well it teaches: what it says as text, what it draws as a picture.</summary>
    public static async Task<int> Lessons(string connectionId, string model, Level level, string name)
    {
        (string Picture, string Question)[] asks =
        [
            ("cell", "Explain how this cell makes its food."), ("circuit", "How does this circuit work?"),
            ("triangle", "Explain Pythagoras' theorem with this triangle."), ("cell", "Where is the nucleus?"),
        ];
        var output = Directory.CreateDirectory(Path.Combine(Folder, "lessons")).FullName;
        await Task.WhenAll(asks.Select(async (ask, number) =>
        {
            var index = Array.FindIndex(Set, t => t.Name == ask.Picture);
            lock (Plain)
            {
                Make(Set[index], index);
            }

            var picture = PictureOf(Set[index], index);
            await using var tutor = new Tutor(
                [Connection(connectionId)], new Fixed(new() { Age = AgeBand.Adult, Level = level, Quick = new(connectionId, model) }), Console.WriteLine);
            await tutor.PrepareAsync(false, default);
            var clock = Stopwatch.StartNew();
            TimeSpan? first = null;
            var commands = new List<ScriptCommand>();
            await foreach (var command in tutor.AskAsync(new(ask.Question, false, picture, [], []), default))
            {
                first ??= clock.Elapsed;
                commands.Add(command);
            }

            var page = new SavedPage(picture.Image.Png, picture.Image.Width, picture.Image.Height, [.. commands.Where(c => c is not Say)]);
            var file = Path.Combine(output, $"{name}-{number + 1}.png");
            await File.WriteAllBytesAsync(file, Sarv.Overlay.SavedPicture.Make(page, "#FF3B6B", 1));
            lock (output)
            {
                Console.WriteLine($"\n{number + 1}. \"{ask.Question}\": {commands.Count} lines, {commands.Count(c => c is not Say)} drawn; first {first?.TotalSeconds:F1} s, whole {clock.Elapsed.TotalSeconds:F1} s");
                commands.ForEach(c => Console.WriteLine(c is Say say ? say.Text : $"    {ScriptWriter.Line(c)}"));
            }
        }));
        Report.Info("pictures", output);
        return 0;
    }

    public static int JudgeFile(string name)
    {
        var answers = File.ReadLines(Path.Combine(Folder, $"{name}.jsonl")).Select(l => JsonSerializer.Deserialize<Answer>(l)!).ToList();
        var map = new PixelMap(new(0, 0, TestCase.Width, TestCase.Height), 0, 0);
        int right = 0, wrong = 0, unknown = 0, lines = 0, skipped = 0, answered = 0, unmarked = 0;
        foreach (var (test, i) in Set.Select((t, i) => (t, i)))
        {
            var parts = Make(test, i);
            foreach (var answer in answers.Where(a => a.Picture == test.Name).OrderBy(a => a.Question))
            {
                var ask = test.Asks[answer.Question];
                map = map with { ImageWidth = answer.Width, ImageHeight = answer.Height };
                var parser = new ScriptParser();
                var commands = answer.Lines.SelectMany(l => parser.Feed(l + "\n")).ToList();
                lines += commands.Count + answer.Skipped.Count;
                skipped += answer.Skipped.Count;

                var notes = new List<string>();
                var (hasMark, hasAsked) = (false, false);
                foreach (var (place, label) in commands.Select(Judge.Mark).OfType<(RectD, string?)>())
                {
                    hasMark = true;
                    var topLeft = map.ToScreen(new(place.X, place.Y));
                    var (across, down) = (map.Monitor.Width / map.ImageWidth, map.Monitor.Height / map.ImageHeight);
                    var mark = new RectD(topLeft.X, topLeft.Y, place.Width * across, place.Height * down);
                    var (verdict, part) = Judge.Of(mark, label, parts, ask);
                    hasAsked |= verdict == Verdict.Right && ask.Expected.Contains(part!.Names[0]);
                    right += verdict == Verdict.Right ? 1 : 0;
                    wrong += verdict == Verdict.Wrong ? 1 : 0;
                    unknown += verdict == Verdict.Unknown ? 1 : 0;
                    if (verdict != Verdict.Right)
                    {
                        notes.Add($"{verdict}: \"{label}\" at {Text(mark)}{(part is null ? "" : $", but {part.Names[0]} is at {Text(part.Places[0])}")}");
                    }
                }

                answered += hasAsked ? 1 : 0;
                unmarked += hasMark ? 0 : 1;
                if (!hasAsked)
                {
                    notes.Add(hasMark ? "What was asked about has no right mark" : "Nothing was marked");
                }

                notes.AddRange(answer.Skipped.Select(s => $"Unreadable: {s}"));
                if (answer.Failure is not null)
                {
                    notes.Add($"Failed: {answer.Failure}. {answer.Why}");
                }

                if (notes.Count > 0)
                {
                    Console.WriteLine($"{test.Name} {answer.Question + 1} \"{ask.Text}\"");
                    notes.ForEach(n => Console.WriteLine($"    {n}"));
                    Console.WriteLine($"    Said: {string.Join(' ', commands.OfType<Say>().Select(s => s.Text))}");
                }
            }
        }

        var questions = Set.Sum(t => t.Asks.Length);
        var times = answers.Where(a => a.FirstLine is not null).Select(a => a.FirstLine!.Value).Order().ToList();
        Console.WriteLine();
        Report.Info("asked", $"{answers.Count} of {questions} questions, {answers.Count(a => a.Failure is not null)} failed");
        Report.Info("marks", $"{right} right, {wrong} wrong, {unknown} unknown; {unmarked} answers without any mark");
        if (times.Count > 0)
        {
            Report.Info("first line", $"half within {times[times.Count / 2]:F1} s, nine of ten within {times[times.Count * 9 / 10]:F1} s, slowest {times[^1]:F1} s");
        }

        var report = new Report();
        report.Check("circles right", right + wrong > 0 && right >= 0.9 * (right + wrong), $"{Share(right, right + wrong)}; {Share(right, right + wrong + unknown)} if unknown ones count as wrong");
        Report.Info("asked thing marked", $"{answered} of {answers.Count}, {Share(answered, answers.Count)}; the rest only spoke, underlined, or found it marked already");
        report.Check("lines readable", skipped <= 0.01 * lines, $"{lines - skipped} of {lines}, {Share(lines - skipped, lines)}");
        return report.ExitCode;
    }

    private static async IAsyncEnumerable<Answer> AskAbout(
        TestCase test, int index, string connectionId, string model, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var picture = PictureOf(test, index);
        var skipped = new List<string>();
        await using var tutor = new Tutor([Connection(connectionId)], new Fixed(new() { Age = AgeBand.Adult, Quick = new(connectionId, model) }), skipped.Add);

        var drawn = new List<ScriptCommand>();
        IReadOnlyList<string> heard = [];
        for (var i = 0; i < test.Asks.Length; i++)
        {
            skipped.Clear();
            var commands = new List<ScriptCommand>();
            double? first = null;
            AiException? failure = null;
            var clock = Stopwatch.StartNew();
            try
            {
                await tutor.PrepareAsync(false, ct);
                clock.Restart();
                await foreach (var command in tutor.AskAsync(new(test.Asks[i].Text, false, picture, drawn, heard), ct))
                {
                    first ??= clock.Elapsed.TotalSeconds;
                    commands.Add(command);
                }
            }
            catch (AiException e)
            {
                failure = e;
            }

            drawn = [.. drawn, .. commands.Where(c => c is not Say)];
            heard = [.. commands.OfType<Say>().Select(s => s.Text)];
            yield return new(
                test.Name, i, picture.Image.Width, picture.Image.Height, [.. commands.Select(ScriptWriter.Line)], [.. skipped], first, clock.Elapsed.TotalSeconds,
                failure?.Failure.ToString(), failure?.Message);
        }
    }

    internal static ScreenPicture PictureOf(TestCase test, int index) => PictureOf(FileOf(test, index));

    /// <param name="file">One of our own pictures, in the size of a test case.</param>
    internal static ScreenPicture PictureOf(string file)
    {
        var monitor = new MonitorInfo("picture", new(0, 0, TestCase.Width, TestCase.Height), 1, true);
        var map = PixelMap.For(monitor);
        var png = PictureFile.Load(file).ToPng(map.ImageWidth, map.ImageHeight);
        return new(new(png, map.ImageWidth, map.ImageHeight), map, monitor, new([], 0, 0), [], Task.FromResult(png));
    }

    internal static IAiConnection Connection(string id) => id switch
    {
        ConnectionIds.ClaudeCode => new ClaudeCodeConnection(Path.Combine(Folder, "private")),
        ConnectionIds.Codex => new CodexConnection(Path.Combine(Folder, "private")),
        _ => throw new ArgumentException($"'{id}' cannot be asked here. Use claude-code or codex."),
    };

    /// <summary>Writes the picture, and gives the places of its parts.</summary>
    internal static List<Part> Make(TestCase test, int index)
    {
        Directory.CreateDirectory(Folder);
        var parts = new Parts();
        PictureFile.Save(FileOf(test, index), TestCase.Width, TestCase.Height, context =>
        {
            using var canvas = new Canvas(context);
            Paint(test, context, canvas, parts);
        });
        return parts.All;
    }

    private static void Paint(TestCase test, Vortice.Direct2D1.ID2D1DeviceContext context, Canvas canvas, Parts parts)
    {
        if (test.Name == "cell")
        {
            PlantCell.Draw(context);
        }

        test.Draw(canvas, parts);
    }

    private static string FileOf(TestCase test, int index, string ending = "") => Path.Combine(Folder, $"{index + 1:00}-{test.Name}{ending}.png");

    private static string Text(RectD r) => string.Create(CultureInfo.InvariantCulture, $"({r.X:F0},{r.Y:F0} {r.Width:F0}x{r.Height:F0})");

    private static string Share(int part, int all) => all == 0 ? "none" : $"{100.0 * part / all:F1}%";

    private sealed record Answer(
        string Picture, int Question, int Width, int Height, IReadOnlyList<string> Lines, IReadOnlyList<string> Skipped,
        double? FirstLine, double Seconds, string? Failure, string? Why);

    internal sealed class Fixed(SarvSettings settings) : ISettingsStore
    {
        public event Action<SarvSettings>? Changed
        {
            add { }
            remove { }
        }

        public SarvSettings Current => settings;

        public void Save(SarvSettings changed) => throw new NotSupportedException();
    }
}
