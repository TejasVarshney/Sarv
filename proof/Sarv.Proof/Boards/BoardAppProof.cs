using System.Diagnostics;
using Sarv.Core.Boards;
using Sarv.Core.Script;
using Sarv.Proof.Island;
using Sarv.Proof.Whole;
using Sarv.Windows;

namespace Sarv.Proof.Boards;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>
/// Opens the board in the program that students get, as the button of the island does, and closes it as Alt+F4 does. It has
/// a folder of its own and no key for its AI, so nothing is sent and the owner's settings are never touched. Then a board
/// from that folder is opened from the list and exported, and after Quit and a new start it is opened again.
/// </summary>
internal static class BoardAppProof
{
    private const uint WmClose = 0x10;
    private const string Title = "Photosynthesis";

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

        var boards = Directory.CreateDirectory(Path.Combine(folder, "saved", "Boards")).FullName;
        var kept = new Blackboard(new(Guid.NewGuid(), "", DateTimeOffset.Now, new(1536, 960), [], [], []));
        foreach (var content in BlocksProof.Contents.Where(c => c is not Picture))
        {
            kept.Add(default, Writer.Teacher, content);
        }

        using (var to = File.Create(Path.Combine(boards, "kept" + BoardFile.Extension)))
        {
            BoardFile.Write(to, kept.State);
        }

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

        var first = FromListToPdf(app);
        Quit(app);

        using var again = new RemoteSarv("--folder", folder, "--obey");
        report.Check("starts again", WholeRun.WaitUntil(() => again.Ask("ready") == "True", TimeSpan.FromSeconds(10)), "after Quit, in the same folder");
        var second = FromListToPdf(again);
        report.Check("reopens", first.Length > 0 && first.SequenceEqual(second), $"the board opened again gives the same PDF, byte for byte: {first.SequenceEqual(second)}");
        Quit(again);
        return report.ExitCode;

        void Quit(RemoteSarv sarv)
        {
            sarv.Tell("quit");
            report.Check("quit", sarv.Process.WaitForExit(9000), "ends when told to");
            if (sarv.Complaints.Length > 0)
            {
                Report.Info("complaints", sarv.Complaints);
            }
        }

        // Opens the board from the folder by its entry in the list, and exports it with the buttons.
        byte[] FromListToPdf(RemoteSarv sarv)
        {
            sarv.Ask("press-boards");
            var found = nint.Zero;
            WholeRun.WaitUntil(() => (found = IslandNative.WindowsOf(sarv.ProcessId).FirstOrDefault(w => IslandNative.VisiblePart(w.Window) == monitor.Bounds).Window) != 0, TimeSpan.FromSeconds(5));
            if (found == 0)
            {
                report.Check("from the list", false, "the board did not open");
                return [];
            }

            // An empty board has no such button.
            var reader = new Reader(found);
            var wasEmpty = reader.Names("Export").Count == 0;
            WholeRun.WaitUntil(() => reader.Names(Title + ",").Count > 0, TimeSpan.FromSeconds(5));
            reader.Press(Title + ",");
            var isThere = WholeRun.WaitUntil(() => reader.Names("Export").Count > 0, TimeSpan.FromSeconds(5));
            report.Check("from the list", wasEmpty && isThere, $"a board of the folder comes up by its entry in the list: {isThere}");

            var before = Pdfs();
            clock.Restart();
            reader.Press("Export");
            WholeRun.WaitUntil(() => reader.Names("PDF").Count > 0, TimeSpan.FromSeconds(3));
            reader.Press("PDF");
            WholeRun.WaitUntil(() => Pdfs().Length > before.Length, TimeSpan.FromSeconds(15));
            var file = Pdfs().Except(before).SingleOrDefault();
            report.Check("exports", file is not null, file is null ? "no PDF came" : $"{Path.GetFileName(file)}, {new FileInfo(file).Length / 1e6:F1} MB, {clock.ElapsedMilliseconds} ms after the button");
            return file is null ? [] : File.ReadAllBytes(file);
        }

        string[] Pdfs() => Directory.GetFiles(Path.Combine(folder, "saved"), "*.pdf", SearchOption.AllDirectories);

        // The app may be writing to it.
        string Log()
        {
            using var reader = new StreamReader(new FileStream(Path.Combine(hidden, "log.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return reader.ReadToEnd();
        }
    }
}
