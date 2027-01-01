using System.Diagnostics;
using System.Globalization;
using NAudio.Wave;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Proof.Boards;
using Sarv.Proof.Island;
using Sarv.Windows;
using Sarv.Windows.Sound;
using Windows.Win32;

namespace Sarv.Proof.Whole;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>
/// From a spoken question to writing on the board and back, with the app's real board, voice and ears. See TestWhole in
/// Sarv.Shell.
/// </summary>
internal static class BoardWhole
{
    private const string Spoken = "Explain this in depth.";
    private const uint DarkBoard = 0x14211F;

    internal static string Folder => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "board-test"));

    /// <param name="isApart">The board opens beside the monitors, and everybody can go on working. Else it covers the screen.</param>
    public static async Task<int> Run(bool isApart)
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var voice = await Prepare();
        while (!isApart && DateTime.Now.Second > 12)
        {
            // The screen is compared with itself 35 seconds later, and the clock in the taskbar must say the same then.
            await Task.Delay(200);
        }

        using var back = isApart ? null : new BackWindow.Remote();
        using var app = new App(isApart ? Png(monitor) : "-");
        Thread.Sleep(500);
        GetsReady(app, report);

        // The window that gets the front back comes up with it. So it has to be the topmost one, as with a student.
        // Its button in the taskbar takes a moment to become still.
        var keyboard = back is null ? null : new BoardKeyboard(back);
        Thread.Sleep(2000);
        var before = isApart ? null : AppProof.Picture(monitor);
        var front = PInvoke.GetForegroundWindow();
        var had = BackWindow.Describe(front);

        // The first question of a day: the speech model is loaded while the student speaks.
        app.Ask($"talk {voice}");
        var (first, _) = app.Finish("first", TimeSpan.FromSeconds(60));
        Judge(report, "spoken", first, "opened-Asked", goal: 1000);
        var board = app.Board();
        InPictures(app, board, monitor, isApart, report);
        if (!isApart)
        {
            OverTheBoard(app, board, monitor, report);
            keyboard?.CheckOpen(report, board);
        }

        using (var pictures = new WindowPicture(board, monitor))
        {
            Thread.Sleep(600);
            pictures.Take()?.Save(Path.Combine(Pictures.Folder("whole-board"), "first.png"));
        }

        // On the open board. The first press of Esc stops the answer, the second closes the board.
        app.Ask($"talk {voice}");
        WholeRun.WaitUntil(() => app.Ask("times").Contains("ink=", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        var sent = Path.Combine(Folder, "sent.png");
        var isForBoard = app.Ask($"sent {sent}") == "True";
        var second = app.Ask("times");
        var share = isApart ? 1 : ShareOfBoard(PictureFile.Load(sent));
        report.Check("open-board", isForBoard && !second.Contains("opened", StringComparison.Ordinal) && share > 0.7,
            $"the second question goes straight to it, with a picture that is {(isApart ? "ours" : $"{share:P0} board")}");
        app.Ask("escape");
        var stopped = WholeRun.WaitUntil(() => app.Ask("teacher") == "Idle", TimeSpan.FromSeconds(2));
        Thread.Sleep(300);
        var stays = app.Ask("board").StartsWith("True", StringComparison.Ordinal) && app.Ask("watches-escape") == "True";

        // Beside the monitors nobody sees it, so Esc is for the window that the owner works in.
        app.Ask(isApart ? "close-board" : "escape");
        var closing = Stopwatch.StartNew();
        var closed = WholeRun.WaitUntil(() => IslandNative.WindowsOf(app.ProcessId).All(w => w.Window != board), TimeSpan.FromSeconds(3));
        var took = closing.ElapsedMilliseconds;
        report.Check("escape", stopped && stays && closed && app.Ask("watches-escape") == "False",
            $"stops the answer: {stopped}, and the board stays: {stays}; then the board goes: {closed}, after {took} ms; Esc is free again: {app.Ask("watches-escape") == "False"}");
        if (before is not null)
        {
            // The taskbar moves its buttons for a moment, when the board's goes.
            var (now, changed, since) = (before, 1, Stopwatch.StartNew());
            while (changed > 0 && since.Elapsed < TimeSpan.FromSeconds(4))
            {
                Thread.Sleep(250);
                now = AppProof.Picture(monitor);
                changed = AppProof.Changed(before, now, monitor.Bounds with { X = 0, Y = 0 });
            }

            report.Check("as-before", changed == 0 && PInvoke.GetForegroundWindow() == front, $"{changed} points of the screen differ from before{(changed > 0 ? $", within {Where(before, now)}" : "")}; the same window is in front: {PInvoke.GetForegroundWindow() == front} ({had}, now {BackWindow.Describe(PInvoke.GetForegroundWindow())})");
        }

        keyboard?.CheckClosed(report);

        // The AI for the screen sends this one to the board.
        app.Ask("ask How do cells live?");
        var (handed, _) = app.Finish("sent there by the AI", TimeSpan.FromSeconds(60));
        Judge(report, "by-the-AI", handed, "opened-ByAi", goal: 1000);
        app.Ask("close-board");
        WholeRun.WaitUntil(() => app.Ask("board").StartsWith("False", StringComparison.Ordinal), TimeSpan.FromSeconds(3));
        FromTheIsland(app, report);

        // Something new on the board, and no two seconds for it to be written in.
        app.Ask("ask How do cells live?");
        app.Finish("before the end", TimeSpan.FromSeconds(60));
        var blocks = app.Ask("board").Split(' ')[1];
        app.Tell("quit");
        var quits = app.Process.WaitForExit(9000);
        var kept = Kept().Select(b => $"{b.Blocks.Count}").ToList();
        report.Check("kept", quits && kept.Contains(blocks), $"blocks on the board when the app was told to quit: {blocks}; in the files after it: {string.Join(", ", kept)}");
        var log = LogOf(Path.Combine(Folder, "private", "log.txt"));
        var tells = new[] { "cells", "depth", "nucleus" }.Any(w => log.Contains(w, StringComparison.OrdinalIgnoreCase));
        report.Check("log", quits && log.Contains("Board opened Asked", StringComparison.Ordinal) && log.Contains("Board opened ByAi", StringComparison.Ordinal)
            && log.Contains("BoardClosed", StringComparison.Ordinal) && !tells, $"says who opened it and that it closed; any word of the question or the answer: {tells}; the app quits: {quits}");
        app.Complain();
        return report.ExitCode;
    }

    /// <summary>One question to the real AI about our own picture, with the board beside the monitors. Nothing of the screen is read.</summary>
    public static async Task<int> Live(string connection, string model)
    {
        if (connection != Sarv.Core.Settings.ConnectionIds.ClaudeCode)
        {
            Console.WriteLine("Only claude-code can be asked here.");
            return 2;
        }

        OurPicture.ForgetCallingSession();
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var voice = await Prepare();
        using var app = new App(Png(monitor), model);
        GetsReady(app, report);
        app.Ask($"talk {voice}");
        var (times, ended) = app.Finish("live", TimeSpan.FromMinutes(3));
        if (ended.Contains("UsageLimit", StringComparison.Ordinal))
        {
            Console.WriteLine("STOPPED: the plan is used up for now.");
            return 1;
        }

        Judge(report, "live", times, "opened-Asked", goal: null);
        var ink = At(times, "ink").FirstOrDefault(double.PositiveInfinity);
        report.Check("first-writing", ended == "Idle" && ink <= 6000, $"{ink:F0} ms after letting go, goal 6000 (with the start of the agent); ends as {ended}; on the board: {app.Ask("board")} (blocks, sentences)");
        if (app.Ask("board").StartsWith("True", StringComparison.Ordinal))
        {
            using var pictures = new WindowPicture(app.Board(), monitor);
            Thread.Sleep(600);
            pictures.Take()?.Save(Path.Combine(Pictures.Folder("whole-board-live"), "live.png"));
        }

        app.Tell("quit");
        report.Check("quit", app.Process.WaitForExit(9000), "ends when told to");
        app.Complain();
        return report.ExitCode;
    }

    /// <summary>The island's button for the boards. Nobody asks anything with it, so no AI hears of it.</summary>
    private static void FromTheIsland(App app, Report report)
    {
        var files = Kept().Count;
        var times = app.Ask("times");
        app.Ask("press-boards");
        var isOpen = WholeRun.WaitUntil(() => app.Ask("board").StartsWith("True", StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        var reader = new Reader(app.Board());
        var isListed = WholeRun.WaitUntil(() => reader.Names().Any(n => n.EndsWith(", Today", StringComparison.Ordinal)), TimeSpan.FromSeconds(3));
        report.Check("boards", files > 0 && isOpen && isListed && app.Ask("times") == times && app.Ask("teacher") == "Idle",
            $"files of closed boards: {files}; the island's button opens the board: {isOpen}, with the list: {isListed}; anything was asked: {app.Ask("times") != times}");
    }

    internal static List<BoardState> Kept()
    {
        var folder = Path.Combine(Folder, "saved", "Boards");
        return !Directory.Exists(folder) ? [] : [.. Directory.GetFiles(folder, "*" + BoardFile.Extension).Select(f =>
        {
            using var from = File.OpenRead(f);
            return BoardFile.Read(from, out _);
        })];
    }

    /// <returns>The file with the spoken question.</returns>
    internal static async Task<string> Prepare()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true); // from an earlier run of this check
        }

        Directory.CreateDirectory(Path.Combine(Folder, "private"));
        File.WriteAllText(Path.Combine(Folder, "private", "first-start.txt"), "Over");
        var models = KokoroProof.Folder() ?? throw new InvalidOperationException("Run tools/models.ps1 first.");
        using var kokoro = new KokoroVoices(() => models, TimeProvider.System);
        var samples = KokoroProof.ForRecognizer(await kokoro.SpeakAsync(Spoken, "af_heart", 1, default));
        var file = Path.Combine(Folder, "question.wav");
        using var wave = new WaveFileWriter(file, new WaveFormat(16_000, 16, 1));
        wave.WriteSamples(samples, 0, samples.Length);
        return file;
    }

    internal static string Png(MonitorInfo monitor)
    {
        var map = PixelMap.For(monitor);
        var file = Path.Combine(Folder, "screen.png");
        File.WriteAllBytes(file, PictureFile.Load(PlantCell.File).ToPng(map.ImageWidth, map.ImageHeight));
        return file;
    }

    internal static void GetsReady(App app, Report report)
    {
        WholeRun.WaitUntil(() => app.Ask("ready") == "True", TimeSpan.FromSeconds(10));
        Thread.Sleep(1500);
        var before = app.Memory;
        var log = Path.Combine(Folder, "private", "log.txt");
        var ready = WholeRun.WaitUntil(() => LogOf(log).Contains("BoardIsReady", StringComparison.Ordinal), TimeSpan.FromSeconds(20));
        Thread.Sleep(1000);
        var more = (app.Memory - before) / 1e6;
        report.Check("ready", ready && more <= 60, $"gets ready by itself: {ready}; that costs {more:F0} MB while the board was never opened, goal 60");
    }

    /// <summary>The app may be writing to it just now, and holds it open for that.</summary>
    internal static string LogOf(string file)
    {
        using var log = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return log.ReadToEnd();
    }

    private static void Judge(Report report, string name, string times, string opened, double? goal)
    {
        // What thinking ended with: the first line of the answer for the board.
        var thought = At(times, "line").SkipWhile(t => At(times, "asked-deep") is [var asked, ..] && t <= asked).FirstOrDefault(double.NaN);
        var (sounds, writes, inks) = (At(times, "sound"), At(times, "write"), At(times, "ink"));
        var open = (At(times, "open").FirstOrDefault(double.NaN), At(times, opened).FirstOrDefault(double.NaN));
        Report.Info("opening", $"{name}: {open.Item2 - open.Item1:F0} ms");
        if (goal is { } most)
        {
            report.Check($"{name}-first", inks.Count > 0 && inks[0] - thought <= most, $"{(inks.Count > 0 ? inks[0] - thought : double.NaN):F0} ms from the end of thinking to the first writing, goal {most}");
        }

        // The first block after each sentence.
        var late = sounds.Select((s, i) => inks.Where(k => k >= s && (i + 1 == sounds.Count || k < sounds[i + 1])).Select(k => k - s).FirstOrDefault(double.NaN)).Where(l => !double.IsNaN(l)).ToList();
        report.Check($"{name}-together", sounds.Count > 0 && late.Count > 0 && late.Skip(1).All(l => l <= 150),
            $"{sounds.Count} sentences heard, {writes.Count} blocks written; writing begins {string.Join(", ", late.Select(l => $"{l:F0}"))} ms after its sentence, goal 150 on the open board");
    }

    internal static List<double> At(string times, string name) => [.. times.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => t.Split('='))
        .Where(t => t[0] == name || t[0].StartsWith(name + "-", StringComparison.Ordinal)).Select(t => double.Parse(t[1], CultureInfo.InvariantCulture))];

    private static void InPictures(App app, nint board, MonitorInfo monitor, bool isApart, Report report)
    {
        var windows = IslandNative.WindowsOf(app.ProcessId);
        var others = windows.Where(w => w.Window != board).ToList();
        var isIn = windows.Any(w => w.Window == board && !w.IsLeftOut);
        var share = isApart ? double.NaN : ShareOfBoard(AppProof.Picture(monitor));
        report.Check("in-pictures", isIn && others.Count > 0 && others.All(w => w.IsLeftOut) && (isApart || share > 0.7),
            $"the board is in pictures of the screen: {isIn}{(isApart ? "" : $" ({share:P0} of one is board)")}; of the {others.Count} other windows {others.Count(w => w.IsLeftOut)} are left out");
    }

    /// <summary>The island lies over the board, and leaves its close button free.</summary>
    private static void OverTheBoard(App app, nint board, MonitorInfo monitor, Report report)
    {
        var pill = app.Ask("pill").Split(' ').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        var island = nint.Parse(app.Ask("windows").Split(' ')[0], CultureInfo.InvariantCulture);
        var middle = new RectD(pill[0] + (pill[2] / 2) - 3, pill[1] + (pill[3] / 2) - 3, 6, 6);
        var close = new RectD(monitor.Bounds.Right - (58 * monitor.Scale), monitor.Bounds.Y + (14 * monitor.Scale), 44 * monitor.Scale, 44 * monitor.Scale);
        var kind = app.Ask("shown");
        report.Check("island", Pictures.IsOurs(middle, island, island) && Pictures.IsOurs(close, board, board) && kind is not "Line",
            $"over the board: {Pictures.IsOurs(middle, island, island)}, as {kind}; the board's close button is free: {Pictures.IsOurs(close, board, board)}");
    }

    private static RectD Where(CapturedFrame before, CapturedFrame now)
    {
        var (left, top, right, bottom) = (now.Width, now.Height, 0, 0);
        for (var y = 0; y < now.Height; y++)
        {
            for (var x = 0; x < now.Width; x++)
            {
                var (a, b) = ((y * before.Stride) + (x * 4), (y * now.Stride) + (x * 4));
                if (Enumerable.Range(0, 3).Any(c => Math.Abs(before.Bgra[a + c] - now.Bgra[b + c]) > 40))
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                }
            }
        }

        return new(left, top, right - left, bottom - top);
    }

    private static double ShareOfBoard(CapturedFrame picture)
    {
        var (found, all) = (0, 0);
        for (var y = 0; y < picture.Height; y += 7)
        {
            for (var x = 0; x < picture.Width; x += 7, all++)
            {
                var i = (y * picture.Stride) + (x * 4);
                found += Math.Abs(picture.Bgra[i + 2] - (int)(DarkBoard >> 16)) + Math.Abs(picture.Bgra[i + 1] - (int)(DarkBoard >> 8 & 0xFF)) + Math.Abs(picture.Bgra[i] - (int)(DarkBoard & 0xFF)) < 20 ? 1 : 0;
            }
        }

        return found / (double)all;
    }

    internal sealed class App : RemoteSarv
    {
        public App(string png, params string[] model)
            : base(["--test-whole", Folder, png, .. model]) => Answer();

        public long Memory
        {
            get
            {
                Process.Refresh();
                return Process.PrivateMemorySize64;
            }
        }

        /// <summary>Its window, which alone is as large as the monitor.</summary>
        public nint Board()
        {
            var size = Monitors.All().Single(m => m.IsPrimary).Bounds;
            return IslandNative.WindowsOf(ProcessId).Single(w => IslandNative.VisiblePart(w.Window) is { } p && p.Width == size.Width && p.Height == size.Height).Window;
        }

        /// <summary>Waits for the end of the answer.</summary>
        public (string Times, string Ended) Finish(string name, TimeSpan longest)
        {
            WholeRun.WaitUntil(() => Ask("teacher") is not ("Idle" or "Listening"), TimeSpan.FromSeconds(8));
            WholeRun.WaitUntil(() => Ask("teacher") is var now && (now == "Idle" || now.StartsWith("Problem", StringComparison.Ordinal)), longest);
            var (times, ended) = (Ask("times"), Ask("teacher"));
            Console.WriteLine($"[{name}] {ended}: {times}");
            return (times, ended);
        }

        public void Complain()
        {
            if (Complaints.Length > 0)
            {
                Report.Info("complaints", Complaints);
            }
        }
    }
}
