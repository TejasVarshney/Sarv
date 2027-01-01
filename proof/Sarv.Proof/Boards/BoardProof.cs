using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Proof.Island;
using Sarv.Windows;
using Windows.Win32;

namespace Sarv.Proof.Boards;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>
/// Times the blackboard on the real screen: it opens at once, writes smoothly and costs nothing when it is still. All that
/// needs no real screen is in <see cref="BoardPictures"/>.
/// </summary>
internal static class BoardProof
{
    private const uint DarkBoard = 0x14211F;

    public static int Run()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        Report.Info("monitor", $"{monitor.Bounds.Width}x{monitor.Bounds.Height} at {monitor.Scale:P0}");

        var covered = Stopwatch.StartNew();
        using var back = new BackWindow.Remote();
        Thread.Sleep(500);
        var keyboard = new BoardKeyboard(back);
        var front = PInvoke.GetForegroundWindow();

        using var app = new RemoteBoard();
        var memory = app.Memory;
        var clock = Stopwatch.StartNew();
        app.Ask("get-ready");
        app.WaitUntilStill(20);
        Report.Info("getting ready", $"{clock.ElapsedMilliseconds} ms, {(app.Memory - memory) / 1e6:F0} MB; nothing of it can be seen: {IslandNative.WindowsOf(app.ProcessId).Count == 0}");

        Opens(app, monitor, report);
        var board = IslandNative.WindowsOf(app.ProcessId).FirstOrDefault(w => IslandNative.VisiblePart(w.Window) == monitor.Bounds).Window;
        report.Check("covers", board != 0 && Pictures.IsOurs(monitor.Bounds, board, board), "exactly the monitor, and above every other window");
        keyboard.CheckOpen(report, board);

        Writes(app, report);
        CostsNothing(app, report);
        HoldsMany(app, memory, report);

        app.Ask("close");
        var closing = Stopwatch.StartNew();
        while (IslandNative.WindowsOf(app.ProcessId).Count > 0 && closing.ElapsedMilliseconds < 2000)
        {
            Thread.Sleep(5);
        }

        var closed = closing.ElapsedMilliseconds;
        Thread.Sleep(100);
        report.Check("close", PInvoke.GetForegroundWindow() == front && closed < 2000, $"gone after {closed} ms; the window that was in front before is in front");
        keyboard.CheckClosed(report);

        Report.Info("covered", $"the screen was covered for {covered.Elapsed.TotalSeconds:F1} s");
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

    private static void Writes(RemoteBoard app, Report report)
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
    }

    private static void CostsNothing(RemoteBoard app, Report report)
    {
        var (before, painted, clock) = (app.Processor, app.Ask("painted"), Stopwatch.StartNew());
        Thread.Sleep(5000);
        var share = (app.Processor - before) / clock.Elapsed;
        report.Check("still", share < 0.02, $"{share:P2} of one core over {clock.Elapsed.TotalSeconds:F1} s, goal 2%; nothing was drawn: {app.Ask("painted") == painted}");
    }

    private static void HoldsMany(RemoteBoard app, long memory, Report report)
    {
        app.AddUntil(59);
        Thread.Sleep(500);
        app.Ask("frames");
        app.Ask($"write {ScriptWriter.Line(new BoardText(BoardTextKind.Note, "Sixty blocks are on this board"))}");
        app.WaitUntilStill(5);
        var gaps = app.Frames();
        Report.Info("going down", $"95% of the gaps within {At(gaps, .95):F1} ms, longest {At(gaps, 1):F1}, while the view goes to the 60th block and it is written");
        Moves("pen", "drawing a long stroke");
        Moves("drag", "dragging a block");
        var more = (app.Memory - memory) / 1e6;
        report.Check("memory", app.Ask("blocks") == "60" && more < 250, $"{more:F0} MB more with the board open and 60 blocks, goal 250");

        void Moves(string what, string said)
        {
            app.Ask("page 1");
            Thread.Sleep(300);
            app.Ask("frames");
            app.Ask($"hand-goes {what}");
            app.WaitUntilStill(6);
            var gaps = app.Frames();
            report.Check(what, gaps.Count > 100 && At(gaps, .95) <= 17.5,
                $"95% of the gaps between frames within {At(gaps, .95):F1} ms, goal 17.5; median {At(gaps, .5):F1}, longest {At(gaps, 1):F1}, {gaps.Count} frames while {said} on a board of 60 blocks");
        }
    }

    private static double At(List<double> of, double share) => of.Count == 0 ? double.NaN : of.Order().ElementAt((int)((of.Count - 1) * share));
}
