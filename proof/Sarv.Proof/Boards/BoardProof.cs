using System.Diagnostics;
using System.Globalization;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Proof.Island;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Sarv.Proof.Boards;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>Proves that the blackboard opens at once, writes smoothly, costs nothing when it is still, and comes back after a reset.</summary>
internal static class BoardProof
{
    private const uint DarkBoard = 0x14211F;

    public static int Run()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        Report.Info("monitor", $"{monitor.Bounds.Width}x{monitor.Bounds.Height} at {monitor.Scale:P0}");
        var folder = Pictures.Folder("board");

        // First of all, because Windows lets a program come to the front only soon after somebody started it.
        var covered = Stopwatch.StartNew();
        using var back = new BackWindow.Remote();
        Thread.Sleep(500);
        var front = PInvoke.GetForegroundWindow();
        var canTakeFront = front == (HWND)back.Handle;
        if (!canTakeFront)
        {
            Report.Info("front", $"{back.Ask("taker")} keeps the front, and Windows gives it to no program of ours. The board can only come above the others.");
        }

        using var app = new RemoteBoard();
        var memory = app.Memory;
        var clock = Stopwatch.StartNew();
        app.Ask("get-ready");
        app.WaitUntilStill(20);
        Report.Info("getting ready", $"{clock.ElapsedMilliseconds} ms, {(app.Memory - memory) / 1e6:F0} MB; nothing of it can be seen: {IslandNative.WindowsOf(app.ProcessId).Count == 0}");

        back.Ask($"allow {app.ProcessId}");
        Opens(app, monitor, report);
        var board = IslandNative.WindowsOf(app.ProcessId).FirstOrDefault(w => IslandNative.VisiblePart(w.Window) == monitor.Bounds).Window;
        var hasFront = PInvoke.GetForegroundWindow() == (HWND)board;
        report.Check("covers", board != 0 && hasFront == canTakeFront && Pictures.IsOurs(monitor.Bounds, board, board),
            $"exactly the monitor, and above every other window; it has the front: {hasFront}");

        Writes(app, board, monitor, folder, report);
        CostsNothing(app, report);
        ComesBack(app, board, monitor, folder, report);
        app.Ask("light on");
        Thread.Sleep(300);
        Save(Path.Combine(folder, "light-page-2.png"), board, monitor, report);
        app.Ask($"down {-monitor.Bounds.Height / monitor.Scale}");
        Thread.Sleep(200);
        Save(Path.Combine(folder, "light-page-1.png"), board, monitor, report);
        app.Ask("zoom 2");
        app.Ask("down 300");
        Thread.Sleep(200);
        Save(Path.Combine(folder, "light-closer.png"), board, monitor, report);
        app.Ask("zoom 0.2");
        Thread.Sleep(200);
        Save(Path.Combine(folder, "light-far.png"), board, monitor, report);
        app.Ask("zoom 2.5");
        app.Ask("light off");
        HoldsMany(app, memory, report);

        app.Ask("close");
        var closing = Stopwatch.StartNew();
        while (IslandNative.WindowsOf(app.ProcessId).Count > 0 && closing.ElapsedMilliseconds < 2000)
        {
            Thread.Sleep(5);
        }

        var closed = closing.ElapsedMilliseconds;
        Thread.Sleep(100);
        report.Check("close", PInvoke.GetForegroundWindow() == front && (!canTakeFront || IslandNative.Focus() == back.Edit) && closed < 2000,
            $"gone after {closed} ms; the window that was in front before is in front{(canTakeFront ? " again, and has the keyboard" : ", as it was all the time")}");

        Report.Info("covered", $"the screen was covered for {covered.Elapsed.TotalSeconds:F1} s");
        Report.Info("folder", folder);
        if (app.Complaints.Length > 0)
        {
            Report.Info("complaints", app.Complaints);
        }

        return report.ExitCode;
    }

    /// <summary>Looks at the screen itself, at a place between the dots where nothing is written.</summary>
    private static void Opens(RemoteBoard app, MonitorInfo monitor, Report report)
    {
        var place = new Pt(monitor.Bounds.X + (28 * monitor.Scale), monitor.Bounds.Y + (28 * monitor.Scale));
        var before = ScreenPixels.At(place);
        var clock = Stopwatch.StartNew();
        app.Tell($"open {PlantCell.File}");
        var (first, full) = (0.0, 0.0);
        while (full == 0 && clock.ElapsedMilliseconds < 3000)
        {
            var (r, g, b) = ScreenPixels.At(place);
            if (first == 0 && (r, g, b) != before)
            {
                first = clock.Elapsed.TotalMilliseconds;
            }

            if (((uint)r << 16 | (uint)g << 8 | b) == DarkBoard)
            {
                full = clock.Elapsed.TotalMilliseconds;
            }
        }

        app.Heard();
        app.WaitUntilStill(3);
        report.Check("open", first is > 0 and <= 150 && full is > 0 and <= 600,
            $"on the screen after {first:F0} ms, goal 150; in full after {full:F0} ms, goal 600");
    }

    private static void Writes(RemoteBoard app, nint board, MonitorInfo monitor, string folder, Report report)
    {
        var contents = BlocksProof.Contents.Select(ScriptWriter.Line).ToList();
        app.Ask("frames");
        for (var i = 0; i < 3; i++)
        {
            app.Ask($"write {contents[i]}");
        }

        app.WaitUntilStill(12);
        var gaps = app.Frames();
        report.Check("writing", gaps.Count > 100 && At(gaps, .95) <= 17.5,
            $"95% of the gaps between frames within {At(gaps, .95):F1} ms, goal 17.5; median {At(gaps, .5):F1}, longest {At(gaps, 1):F1}, {gaps.Count} frames for three blocks");

        // The rest of the first page, with a picture of ours as if it were the student's screen.
        for (var i = 3; i < contents.Count; i++)
        {
            if (BlocksProof.Contents[i] is not (Sketch or Picture))
            {
                app.Ask($"add {contents[i]}");
            }
        }

        app.Ask("draw");
        app.Ask("keep");
        Thread.Sleep(400);
        Save(Path.Combine(folder, "dark-page-1.png"), board, monitor, report);
        app.Ask($"write {ScriptWriter.Line(BlocksProof.Contents.OfType<Sketch>().Single())}");
        Thread.Sleep(2200);
        Save(Path.Combine(folder, "dark-writing.png"), board, monitor, report);
        app.Ask("finish");
        app.WaitUntilStill(3);
        Thread.Sleep(300);
    }

    private static void CostsNothing(RemoteBoard app, Report report)
    {
        var (before, painted, clock) = (app.Processor, app.Ask("painted"), Stopwatch.StartNew());
        Thread.Sleep(5000);
        var share = (app.Processor - before) / clock.Elapsed;
        report.Check("still", share < 0.02, $"{share:P2} of one core over {clock.Elapsed.TotalSeconds:F1} s, goal 2%; nothing was drawn: {app.Ask("painted") == painted}");
    }

    private static void ComesBack(RemoteBoard app, nint board, MonitorInfo monitor, string folder, Report report)
    {
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        var before = Pictures.Take(capture, board, board, monitor, monitor.Bounds, 0);
        before?.Save(Path.Combine(folder, "dark-page-2.png"));
        var painted = app.Ask("painted");
        app.Ask("lose");
        var clock = Stopwatch.StartNew();
        Thread.Sleep(50);
        long? same = null;
        while (before is not null && same is null && clock.ElapsedMilliseconds < 3000)
        {
            same = Pictures.Take(capture, board, board, monitor, monitor.Bounds, 0) is { } after && Differences(before, after) == 0 ? clock.ElapsedMilliseconds : null;
        }

        var isDrawnAgain = app.Ask("painted") != painted;
        report.Check("reset", same <= 2000 && isDrawnAgain,
            before is null ? $"in the way was {Pictures.InTheWay(monitor.Bounds, board)}" : $"drawn again: {isDrawnAgain}; the same picture, pixel by pixel, after {same} ms, goal 2000");
    }

    private static void HoldsMany(RemoteBoard app, long memory, Report report)
    {
        for (var i = int.Parse(app.Ask("blocks"), CultureInfo.InvariantCulture); i < 59; i++)
        {
            app.Ask($"add {ScriptWriter.Line(BlocksProof.Contents[i % BlocksProof.Contents.Length])}");
        }

        Thread.Sleep(500);
        app.Ask("frames");
        app.Ask($"write {ScriptWriter.Line(new BoardText(BoardTextKind.Note, "Sixty blocks are on this board"))}");
        app.WaitUntilStill(5);
        var gaps = app.Frames();
        Report.Info("going down", $"95% of the gaps within {At(gaps, .95):F1} ms, longest {At(gaps, 1):F1}, while the view goes to the 60th block and it is written");
        var more = (app.Memory - memory) / 1e6;
        report.Check("memory", app.Ask("blocks") == "60" && more < 250, $"{more:F0} MB more with the board open and 60 blocks, goal 250");
    }

    private static void Save(string path, nint board, MonitorInfo monitor, Report report)
    {
        var saved = Pictures.Save(path, board, board, monitor, monitor.Bounds, 0, 1);
        report.Check("picture", saved, saved ? path : $"nothing was saved, in the way was {Pictures.InTheWay(monitor.Bounds, board)}");
    }

    private static int Differences(Crop a, Crop b) => a.Pixels.Zip(b.Pixels).Count(p => p.First != p.Second);

    private static double At(List<double> of, double share) => of.Count == 0 ? double.NaN : of.Order().ElementAt((int)((of.Count - 1) * share));

    private sealed class RemoteBoard : RemoteSarv
    {
        public RemoteBoard()
            : base("--test-board", "--obey", "--visible-to-capture") => Answer();

        public long Memory
        {
            get
            {
                Process.Refresh();
                return Process.PrivateMemorySize64;
            }
        }

        public TimeSpan Processor
        {
            get
            {
                Process.Refresh();
                return Process.TotalProcessorTime;
            }
        }

        /// <summary>Takes the answer to an order that was only told.</summary>
        public void Heard() => Answer();

        public void WaitUntilStill(double seconds)
        {
            for (var clock = Stopwatch.StartNew(); Ask("going") == "yes"; Thread.Sleep(10))
            {
                if (clock.Elapsed.TotalSeconds > seconds)
                {
                    throw new TimeoutException("The blackboard takes too long.");
                }
            }
        }

        /// <summary>The time between all frames since the last call, in ms.</summary>
        public List<double> Frames() => [.. Ask("frames").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(g => double.Parse(g, CultureInfo.InvariantCulture))];
    }
}
