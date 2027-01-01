using System.Diagnostics;
using Sarv.Proof.Island;
using Sarv.Proof.Whole;
using Sarv.Windows;

namespace Sarv.Proof.Boards;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>
/// Opens the board in the program that students get, as the button of the island does, and closes it as Alt+F4 does. It has
/// a folder of its own and no key for its AI, so nothing is sent and the owner's settings are never touched.
/// </summary>
internal static class BoardAppProof
{
    private const uint WmClose = 0x10;

    public static int Run()
    {
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "board-app-test"));
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true); // from an earlier run of this check
        }

        var hidden = Directory.CreateDirectory(Path.Combine(folder, "private")).FullName;
        File.WriteAllText(Path.Combine(hidden, "settings.json"), """{ "Age": "Adult", "Quick": { "ConnectionId": "api", "Model": "none" } }""");
        File.WriteAllText(Path.Combine(hidden, "first-start.txt"), "Over");

        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var back = new BackWindow.Remote();
        using var app = new RemoteSarv("--folder", folder, "--obey");
        bool IsInLog(string note) => WholeRun.WaitUntil(() => File.Exists(Path.Combine(hidden, "log.txt")) && Log().Contains(note, StringComparison.Ordinal), TimeSpan.FromSeconds(20));
        report.Check("ready", IsInLog("BoardIsReady"), "the board gets ready by itself");
        var keyboard = new BoardKeyboard(back);

        var clock = Stopwatch.StartNew();
        app.Ask("press-board");
        var board = nint.Zero;
        WholeRun.WaitUntil(() => (board = IslandNative.WindowsOf(app.ProcessId).FirstOrDefault(w => IslandNative.VisiblePart(w.Window) == monitor.Bounds).Window) != 0, TimeSpan.FromSeconds(5));
        var isInLog = IsInLog("Board opened Button");
        var took = clock.ElapsedMilliseconds;
        Thread.Sleep(600);
        report.Check("opens", board != 0 && isInLog && Pictures.IsOurs(monitor.Bounds.Inflate(-monitor.Bounds.Height / 4), board, board),
            $"the board of the students' program covers the monitor: {board != 0}; its log says so after {took} ms: {isInLog}");
        keyboard.CheckOpen(report, board);

        IslandNative.PostMessage(board, WmClose, 0, 0);
        var closed = WholeRun.WaitUntil(() => IslandNative.WindowsOf(app.ProcessId).All(w => w.Window != board), TimeSpan.FromSeconds(3));
        Thread.Sleep(150);
        report.Check("closes", closed && IsInLog("BoardClosed"), $"the board goes, and the app lives on: {app.Ask("teacher")}");
        keyboard.CheckClosed(report);

        app.Tell("quit");
        report.Check("quit", app.Process.WaitForExit(9000), "ends when told to");
        if (app.Complaints.Length > 0)
        {
            Report.Info("complaints", app.Complaints);
        }

        return report.ExitCode;

        // The app may be writing to it.
        string Log()
        {
            using var reader = new StreamReader(new FileStream(Path.Combine(hidden, "log.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return reader.ReadToEnd();
        }
    }
}
