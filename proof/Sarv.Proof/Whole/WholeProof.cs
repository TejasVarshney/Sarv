using System.Diagnostics;
using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Overlay;
using Sarv.Proof.Island;
using Sarv.Shell.Logic;

namespace Sarv.Proof.Whole;

/// <summary>Everything together, from the key to the last stroke, over our own test page.</summary>
internal static class WholeProof
{
    private const double Near = 3;

    /// <summary>Where the page is scrolled to while the AI thinks. Most of the cell stays on the screen.</summary>
    private static readonly int[] Scrolls = [160, 30, 200, 90, 0];

    private static string Folder => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "whole-test"));

    private static SarvFolders Folders()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true); // from an earlier run of this check
        }

        return new(Path.Combine(Folder, "private"), Path.Combine(Folder, "saved"));
    }

    /// <summary>With prepared answers, so that nothing is sent.</summary>
    public static async Task<int> WithoutAi()
    {
        var recordings = SpeechProof.Recordings();
        if (recordings.Count == 0 || OurPicture.TestPictureFile() is null)
        {
            Console.WriteLine("The recordings or the test picture are missing.");
            return 2;
        }

        var report = new Report();
        var folders = Folders();
        var canned = new CannedTutor();
        await using var run = new WholeRun(folders, new(ConnectionIds.ClaudeCode, "nobody is asked"), canned);
        Thread.Sleep(1000);

        var before = AppProof.Picture(run.Monitor);
        var first = run.Ask(recordings[0].Samples);
        Tell("first", first);
        Console.WriteLine($"    {run.Steps}");
        if (Stopped(run))
        {
            return 1;
        }

        report.Check("heard", first.Question?.Contains("nucleus", StringComparison.OrdinalIgnoreCase) == true && first.End.State == TeacherState.Idle, $"\"{first.Question}\", ends as {first.End.State}");
        var second = run.Ask(recordings[0].Samples);
        Tell("second", second);
        Console.WriteLine($"    {run.Steps}");
        JudgeSound(report, run, [first, second]);
        JudgePlaces(report, "places", second.Items, 0, atLeast: second.Items.Count);
        var now = AppProof.Picture(run.Monitor);
        var ink = second.Items.Select(i => AppProof.Changed(before, now, i.Command.Area()!.Value.Inflate(6))).ToArray();
        report.Check("on-the-screen", ink.Length > 0 && ink.All(i => i > 200), $"px of ink at each drawing: {string.Join(", ", ink)}");

        // Saved with the drawings on it, as the button does.
        var saving = Stopwatch.StartNew();
        var saved = await new Saving(folders.Saved).SaveAsync(
            run.Stage.Items, [run.Monitor], run.All.Screen, DateTimeOffset.Now, (page, scale) => SavedPicture.Make(page, run.Settings.Current.PenColour, scale));
        JudgeSaved(report, saved, saving.Elapsed);

        // Another question while a sentence is being spoken.
        run.Begin(recordings[0].Samples);
        WholeRun.WaitUntil(() => run.Speaker.Began.Count > 0, TimeSpan.FromSeconds(10));
        Thread.Sleep(300);
        var wasSpeaking = run.Speaker.IsSpeaking;
        var pressed = run.Now;
        run.Press(TalkKeyEvent.Pressed);
        run.Press(TalkKeyEvent.Started);
        WholeRun.WaitUntil(() => !run.Speaker.IsSpeaking, TimeSpan.FromSeconds(3));
        var silent = run.Speaker.Silent - pressed;
        report.Check("second-question", wasSpeaking && silent <= 100, $"was speaking: {wasSpeaking}; silent after {silent:F0} ms, goal 100");
        run.Press(TalkKeyEvent.Cancelled);
        run.Clear();

        foreach (var to in Scrolls)
        {
            canned.Position = run.Position;
            var from = run.Position;
            var scrolling = ScrollMeanwhile(run, to);
            run.Ask(recordings[0].Samples);
            await scrolling.WaitAsync(TimeSpan.FromSeconds(5));
            Thread.Sleep(500);
            JudgePlaces(report, $"scroll {from} to {run.Position}", run.Stage.Items, run.Position - from, atLeast: 1);
            if (Stopped(run))
            {
                return 1;
            }

            run.Clear();
        }

        var closed = WholeRun.WaitUntil(() => run.Captures.Open == 0, TimeSpan.FromSeconds(12));
        report.Check("captures", closed, $"{run.Captures.Opened} were opened; {run.Captures.Open} are open when nothing is drawn and nobody asks");
        return report.ExitCode;
    }

    /// <param name="only">For looking at one part: "questions" or "scroll".</param>
    public static async Task<int> Live(string connection, string model, string? only)
    {
        OurPicture.ForgetCallingSession();
        var recordings = SpeechProof.Recordings();
        if (recordings.Count == 0 || OurPicture.TestPictureFile() is null)
        {
            Console.WriteLine("The recordings or the test picture are missing.");
            return 2;
        }

        var report = new Report();
        await using var run = new WholeRun(Folders(), new(connection, model), null);
        Thread.Sleep(1000);
        var answers = new List<Answered>();
        int circles = 0, right = 0;
        for (var round = 1; round <= 2 && only != "scroll"; round++)
        {
            foreach (var (name, samples) in recordings)
            {
                var answer = run.Ask(samples);
                Tell($"{name}, round {round}", answer);
                Console.WriteLine($"    {run.Steps}");
                if (Stopped(run) || IsAtLimit(answer))
                {
                    return 1;
                }

                answers.Add(answer);
                foreach (var circle in answer.Items.Select(i => i.Command).OfType<Circle>())
                {
                    if ((circle.Label ?? circle.Target) is { } label && PlantCell.Named(label) is { } part)
                    {
                        var isRight = PlantCell.Marks(part, new(circle.Center.X - circle.Rx, circle.Center.Y - circle.Ry, circle.Rx * 2, circle.Ry * 2));
                        (circles, right) = (circles + 1, right + (isRight ? 1 : 0));
                        Console.WriteLine($"      {(isRight ? "covers" : "MISSES")} the {part.Names[0]}");
                    }
                }

                run.Clear();
            }
        }

        if (answers.Count > 0)
        {
            var lines = answers.Select(a => a.FirstLine ?? double.PositiveInfinity).ToArray();
            report.Check("first-line", lines.Count(l => l <= 2500) >= lines.Length * 0.8, $"{lines.Count(l => l <= 2500)} of {lines.Length} within 2500 ms: {string.Join(", ", lines.Select(l => $"{l:F0}"))}");
            JudgeSound(report, run, answers);
            report.Check("circles", circles > 0 && right >= circles * 0.9, $"{right} of {circles} cover the right part");
        }

        var (clear, drawn) = (0, 0);
        for (var i = 0; i < Scrolls.Length && only != "questions"; i++)
        {
            var from = run.Position;
            var scrolling = ScrollMeanwhile(run, Scrolls[i]);
            var answer = run.Ask(recordings[i % recordings.Count].Samples);
            await scrolling.WaitAsync(TimeSpan.FromSeconds(5));
            Thread.Sleep(500);
            Tell($"scrolled from {from} to {run.Position}", answer);
            if (Stopped(run) || IsAtLimit(answer))
            {
                return 1;
            }

            var items = run.Stage.Items;
            JudgePlaces(report, $"scroll {from} to {run.Position}", items, run.Position - from, atLeast: 0);
            (clear, drawn) = (clear + items.Count(d => d.State == DrawnState.Visible), drawn + items.Count);
            run.Clear();
        }

        if (only != "questions")
        {
            // All faint would never be wrong either, but nobody could learn from it.
            report.Check("still clear", clear >= drawn * 0.7, $"{clear} of {drawn} drawings are clear after the page moved");
        }

        return report.ExitCode;
    }

    /// <summary>Moves the page as soon as the question has gone to the AI, beside it, for the question must not wait.</summary>
    /// <returns>Over when the page has moved; faults if it did not.</returns>
    private static Task ScrollMeanwhile(WholeRun run, int to)
    {
        var moved = new TaskCompletionSource();
        run.Tutor.Asked = () =>
        {
            run.Tutor.Asked = null;
            _ = Task.Run(() =>
            {
                try
                {
                    run.Scroll(to, 0.5);
                    moved.SetResult();
                }
                catch (Exception e)
                {
                    moved.SetException(e);
                }
            });
        };
        return moved.Task;
    }

    private static bool Stopped(WholeRun run)
    {
        if (run.Tutor.WasStopped)
        {
            Console.WriteLine("STOPPED: something else was on the screen. That picture was not sent.");
        }

        return run.Tutor.WasStopped;
    }

    private static bool IsAtLimit(Answered answer)
    {
        if (answer.End.Problem is TeacherProblem.UsageLimit)
        {
            Console.WriteLine($"STOPPED: {answer.End.Detail}");
        }

        return answer.End.Problem is TeacherProblem.UsageLimit;
    }

    private static void Tell(string name, Answered a)
    {
        Console.WriteLine();
        Console.WriteLine($"[{name}] {a.Question}  ({a.End.State} {a.End.Problem} {a.End.Detail})");
        foreach (var command in a.Commands)
        {
            Console.WriteLine($"    {(command is Say say ? $"say: {say.Text}" : ScriptWriter.Line(command))}");
        }

        Console.WriteLine($"    ms since release: asked {a.AskedAt:F0}, first line {a.FirstLine:F0}, first sound {a.FirstSound:F0}; drawings after their sentence: {string.Join(", ", a.Together.Select(t => $"{t:F0}"))}");
    }

    private static void JudgeSound(Report report, WholeRun run, IReadOnlyList<Answered> answers)
    {
        // One that can be spoken and was not counts as never.
        var sounds = answers.Where(a => a.Commands.FirstOrDefault() is Say say && run.Speaker.CanSpeak(say.Text))
            .Select(a => (a.FirstSound ?? double.PositiveInfinity) - a.FirstLine!.Value).ToArray();
        report.Check("first-sound", sounds.Length > 0 && sounds.All(s => s <= 300), $"{string.Join(", ", sounds.Select(s => $"{s:F0}"))} ms after the first line, goal 300");
        var together = answers.SelectMany(a => a.Together).ToArray();
        var missing = answers.Sum(a => a.NeverBegan);
        report.Check("together", together.Length > 0 && missing == 0 && together.All(t => Math.Abs(t) <= 300),
            $"{missing} drawings never began; {together.Count(t => Math.Abs(t) <= 300)} of {together.Length} drawings begin within 300 ms of their sentence, at most {(together.Length > 0 ? together.Max(Math.Abs) : 0):F0}");
    }

    /// <summary>A drawing that is not faint must be where its place on the page is now.</summary>
    private static void JudgePlaces(Report report, string name, IReadOnlyList<DrawnItem> items, int scrolled, int atLeast)
    {
        var off = items.Where(i => i.State == DrawnState.Visible)
            .Select(i => (Now: i.Command.Area()!.Value, Made: i.AsMade.Area()!.Value))
            .Select(a => Math.Max(Math.Abs(a.Now.X - a.Made.X), Math.Abs(a.Now.Y - (a.Made.Y - scrolled)))).ToArray();
        report.Check(name, items.Count > 0 && off.Length >= atLeast && off.All(o => o <= Near),
            $"{off.Count(o => o <= Near)} of {off.Length} clear drawings on the right spot (at most {(off.Length > 0 ? off.Max() : 0):F1} px off); {string.Join(", ", items.GroupBy(i => i.State).Select(g => $"{g.Count()} {g.Key}"))}");
    }

    private static void JudgeSaved(Report report, Saved saved, TimeSpan took)
    {
        if (saved.Path is null)
        {
            report.Check("saved", false, saved.Message);
            return;
        }

        var picture = PictureFile.Load(saved.Path);
        using var file = File.OpenRead(Path.ChangeExtension(saved.Path, ".sarv"));
        var again = SavedDrawingFile.Read(file);
        using var png = new MemoryStream(again.Pages[0].Png);
        var isClean = OurPicture.IsOurPicture(PictureFile.Load(png), StageWindow.PlantAt(0));
        var place = PlantCell.Named("vacuole")!.Places[0];
        var inked = Enumerable.Range(0, picture.Height).Count(y =>
        {
            var i = (y * picture.Stride) + ((int)(place.X + (place.Width / 2)) * 4);
            return picture.Bgra[i + 2] > 220 && picture.Bgra[i + 1] < 120;
        });
        report.Check("saved", isClean && again.Pages.Count == 1 && inked >= 6,
            $"{again.Pages.Count} page with {again.Pages[0].Commands.Count} drawings after {took.TotalMilliseconds:F0} ms; the picture kept to draw on is without ink: {isClean}; ink across the vacuole's middle in the PNG: {inked} px");
    }

    /// <summary>What it costs to do nothing: the real program, and then drawings on a page that stands still.</summary>
    public static async Task<int> Idle()
    {
        var report = new Report();
        var folders = Folders();
        Directory.CreateDirectory(folders.Private);

        // Without a key for this AI, nothing can be sent, even if the owner holds the shortcut meanwhile.
        File.WriteAllText(folders.Settings, """{ "Age": "Adult", "Quick": { "ConnectionId": "anthropic-api", "Model": "claude-sonnet-5-6" } }""");
        File.WriteAllText(folders.FirstStart, "Over");
        using (var app = new RemoteSarv("--folder", Folder, "--obey"))
        {
            WholeRun.WaitUntil(() => app.Ask("ready") == "True", TimeSpan.FromSeconds(10));
            Thread.Sleep(5000);
            var share = Share(app.Process, 60);
            app.Process.Refresh();
            var memory = app.Process.PrivateMemorySize64 / 1048576.0;
            report.Check("idle", share < 0.5, $"{share:F2}% of one processor core over 60 s with nothing drawn, goal 0.5");
            report.Check("memory", memory < 250, $"{memory:F0} MB of its own, {app.Process.WorkingSet64 / 1048576.0:F0} MB in use, goal 250; no window open, no speech model, no AI");
            app.Tell("quit");
            app.Process.WaitForExit(9000);
        }

        await using var run = new WholeRun(folders, new(ConnectionIds.ClaudeCode, "nobody is asked"), new CannedTutor());
        var answer = Guid.NewGuid();
        run.Expect();
        var picture = await run.All.Screen.TakeAsync(run.Monitor, default);
        run.Stage.Begin(answer, picture);
        foreach (var (part, i) in PlantCell.Parts.Take(5).SelectMany(p => p.Places).Select((p, i) => (p, i)))
        {
            _ = run.Stage.DrawAsync(answer, new Circle(new(part.X + (part.Width / 2), part.Y + (part.Height / 2)), part.Width / 2, part.Height / 2, $"{i}", null), default);
        }

        run.Stage.End(answer);
        Thread.Sleep(6000);
        var (pictures, me) = (run.Captures.Pictures, Process.GetCurrentProcess());
        var drawn = Share(me, 30);
        var perSecond = (run.Captures.Pictures - pictures) / 30.0;
        Report.Info("still page", $"{drawn:F1}% of one core with {run.Stage.Items.Count} drawings on it; Windows sent {perSecond:F1} pictures a second"
            + $"; {run.Stage.Items.Count(i => i.State == DrawnState.Visible)} are clear");
        run.Clear();
        var closed = WholeRun.WaitUntil(() => run.Captures.Open == 0, TimeSpan.FromSeconds(12));
        var opened = run.Captures.Opened;
        var nothing = Share(me, 15);
        report.Check("nothing-drawn", closed && run.Captures.Opened == opened && nothing < 0.5, $"{nothing:F2}% of one core with the same parts after Clear; {run.Captures.Open} captures open, {run.Captures.Opened - opened} opened meanwhile");

        // The same page without a drawing or a thread of ours at work: what is left comes from other programs.
        var alone = 0;
        using (var source = run.Captures.Of(run.Monitor))
        {
            for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(10);)
            {
                alone += source.TryNext(TimeSpan.FromMilliseconds(100), out var _) == Sarv.Windows.FrameStatus.Ok ? 1 : 0;
            }
        }

        Report.Info("other programs", $"without any drawing Windows sends {alone / 10.0:F1} pictures a second of the same still page");
        return report.ExitCode;
    }

    private static double Share(Process process, int seconds)
    {
        process.Refresh();
        var (before, clock) = (process.TotalProcessorTime, Stopwatch.StartNew());
        Thread.Sleep(TimeSpan.FromSeconds(seconds));
        process.Refresh();
        return (process.TotalProcessorTime - before) / clock.Elapsed * 100;
    }
}
