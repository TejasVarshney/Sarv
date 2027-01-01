using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Proof.Island;
using Sarv.Windows;

namespace Sarv.Proof.Boards;

/// <summary>
/// The toolbar, the list of boards and a board that comes back, with 200 files in a folder of our own. As with
/// <see cref="BoardPictures"/>, nothing of it can be seen on the screen.
/// </summary>
internal static class KeptBoardsProof
{
    private const int Many = 200;
    private const string Cells = "The parts of a plant cell", Hindi = "प्रकाश संश्लेषण", Drawing = "Saved drawing", Damaged = "Supply and demand";

    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "kept-boards-test"));

    public static void Run(MonitorInfo monitor, string folder, Report report)
    {
        MakeFiles();
        using var app = new RemoteBoard("--apart", "--folder", Root);
        using var watch = new BoardPictures.Watch(app.ProcessId);
        try
        {
            TakeAll(app, monitor, folder, report);
        }
        catch (InvalidOperationException) when (watch.HasStoppedIt)
        {
            // The line below says why.
        }

        watch.Check(report);
        if (app.Complaints.Length > 0)
        {
            Report.Info("complaints", app.Complaints);
        }
    }

    private static void TakeAll(RemoteBoard app, MonitorInfo monitor, string folder, Report report)
    {
        app.Ask("get-ready");
        app.WaitUntilStill(20);

        // From the island, with the whole way: the window, 200 files and the list.
        var clock = Stopwatch.StartNew();
        app.Ask("open-list");
        app.WaitUntilStill(5);
        Report.Info("opens-with-list", $"the first frame of the board after {clock.ElapsedMilliseconds} ms");
        using var pictures = new WindowPicture(IslandNative.WindowsOf(app.ProcessId).Single().Window, monitor);
        Save("dark-list");
        app.Ask("hide-list");
        Save("dark-toolbar");

        var costs = app.Ask("list-costs").Split(' ');
        report.Check("list", int.Parse(costs[0], CultureInfo.InvariantCulture) < 200, $"the newest 50 of {Many} boards are read in {costs[0]} ms, at most {costs[1]}, goal 200");
        ListIsThere();

        // As a screen reader presses them, so the real buttons and the real list are in it.
        var reader = new Reader(IslandNative.WindowsOf(app.ProcessId).Single().Window);
        Thread.Sleep(300);
        report.Check("names", reader.Names(Cells + ", Today").Count > 0 && reader.Names(Hindi).Count > 0 && reader.Names("Close the board").Count > 0,
            $"a screen reader says: {string.Join(" | ", reader.Names().Distinct().Take(8))}");

        // WinUI makes entries only for what is near. Lesson 145 is the 57th.
        var hadIt = reader.Names("Lesson 145").Count > 0;
        report.Check("more", reader.Press("Show more") && Settles(() => reader.Names("Lesson 145").Count > 0) && !hadIt, "the last entry brings more than the first 50");
        var isPressed = reader.Press(Cells + ",");
        report.Check("chosen", isPressed && Settles(() => app.Ask("title") == Cells), $"pressed in the list: {isPressed}; the board that came: {app.Ask("title")}");
        Save("dark-reopened");
        report.Check("button", reader.Press("Boards") && Settles(() => reader.Names(Hindi).Count > 0), "the button of the toolbar brings the list");
        Save("dark-list-over-board");
        app.Ask("light on");
        Save("light-list-over-board");
        var painted = app.Ask("painted");
        var clockOfOne = Stopwatch.StartNew();
        app.Ask($"choose {Hindi}");
        var isBack = Settles(() => app.Ask("painted") != painted && app.Ask("title") == Hindi);
        report.Check("reopens", isBack && clockOfOne.ElapsedMilliseconds < 1000, $"a board of 10 blocks is there {clockOfOne.ElapsedMilliseconds} ms after it was chosen, goal 1000");
        Save("light-reopened");
        app.Ask("open-list");
        app.Ask($"choose {Drawing}");
        app.WaitUntilStill(5);
        Save("light-drawing-on-board");
        app.Ask("light off");
        Save("dark-drawing-on-board");
        app.Ask("open-list");
        app.Ask($"choose {Damaged}");
        app.WaitUntilStill(5);
        Save("dark-list-problem");
        report.Check("damaged", app.Ask("title") == "" && reader.Names("This one can't be opened").Count > 0, "a board that is damaged inside is said in the list, and the one of now stays");
        app.Ask("hide-list");

        // With the picture of a screen that can be kept.
        app.Ask("close");
        app.Ask("new");
        Thread.Sleep(400);
        app.Ask($"open {PlantCell.File}");
        app.WaitUntilStill(5);
        app.AddUntil(5);
        Save("dark-toolbar-keep");
        var blocks = app.Ask("blocks");
        report.Check("keep", reader.Press("Keep screenshot") && Settles(() => app.Ask("blocks") != blocks && reader.Names("Keep screenshot").Count == 0),
            "the button puts the picture on the board, and goes");
        Save("dark-screen-kept");

        app.AddUntil(70);
        var writing = app.Ask("write-costs").Split(' ');
        report.Check("writing", int.Parse(writing[0], CultureInfo.InvariantCulture) < 2000,
            $"{writing[2]} blocks, 5 of them pictures, {writing[3]} MB: written in {writing[0]} ms, at most {writing[1]}, away from the thread of the windows");
        app.Ask("new");
        Thread.Sleep(300);
        Directory.Delete(Path.Combine(Root, "saved"), recursive: true);
        app.Ask("open-list");
        Save("dark-list-empty");
        app.Ask("close");

        static bool Settles(Func<bool> happens) => SpinWait.SpinUntil(happens, 2000);

        void Save(string name)
        {
            Thread.Sleep(600);
            var picture = pictures.Take();
            picture?.Save(Path.Combine(folder, $"{name}.png"));
            report.Check("picture", picture is not null, picture is null ? $"{name}: Windows gave none" : $"{name}.png");
        }

        void ListIsThere()
        {
            if (pictures.Take() is not { } before)
            {
                report.Check("list-shown", false, "Windows gave no picture");
                return;
            }

            // Nothing else on the board moves, so what is different is the list.
            var clock = Stopwatch.StartNew();
            app.Ask("open-list");
            while (pictures.Take() is { } now && now.Pixels.AsSpan().SequenceEqual(before.Pixels) && clock.ElapsedMilliseconds < 3000)
            {
            }

            report.Check("list-shown", clock.ElapsedMilliseconds < 400, $"the list begins to come {clock.ElapsedMilliseconds} ms after the button, goal 400");
        }
    }

    private static void MakeFiles()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true); // from an earlier run of this check
        }

        var saved = Path.Combine(Root, "saved");
        var boards = Directory.CreateDirectory(Path.Combine(saved, "Boards")).FullName;
        var png = File.ReadAllBytes(PlantCell.File);
        string[] titles =
        [
            Cells, Hindi, "Why is the sky blue in the day, and why does it turn red…", "Quadratic equations", "न्यूटन के गति के नियम",
            "French Revolution", Damaged,
        ];
        for (var i = 0; i < Many; i++)
        {
            var title = i < titles.Length ? titles[i] : $"Lesson {Many - i}";
            var board = new Blackboard(new(Guid.NewGuid(), "", DateTimeOffset.Now.AddDays(-i), new(1536, 960), [], [], []));
            board.Add(default, Writer.Teacher, new BoardText(BoardTextKind.Heading, title));
            foreach (var content in BlocksProof.Contents.Skip(1 + (i % 3)).Take(i < 3 ? 9 : 5))
            {
                var block = board.Add(default, Writer.Teacher, content);
                if (content is Picture wanted)
                {
                    board.SetPicture(block.Id, wanted, new(png, PlantCell.Width, PlantCell.Height, "Sarv, CC0 1.0", null));
                }
            }

            var file = Path.Combine(boards, $"{i:D3}{BoardFile.Extension}");
            using (var to = File.Create(file))
            {
                if (title == Damaged)
                {
                    // Its beginning is whole, so that it is in the list.
                    using var zip = new ZipArchive(to, ZipArchiveMode.Create);
                    using var description = new StreamWriter(zip.CreateEntry("board.json").Open());
                    description.Write($$"""{"version":1,"id":"{{board.State.Id}}","title":"{{title}}","made":"{{board.State.Made:O}}","page":[1,1],"blocks":7}""");
                }
                else
                {
                    BoardFile.Write(to, board.State);
                }
            }

            File.SetLastWriteTime(file, DateTime.Now.AddDays(i < 2 ? 0 : 1 - i).AddMinutes(-i));
        }

        // Two pages of a screen, with what was drawn on them, from the day before yesterday.
        var nucleus = new Circle(new(600, 470), 175, 160, "Nucleus", null);
        var drawing = Path.Combine(saved, "today.sarv");
        using (var to = File.Create(drawing))
        {
            SavedDrawingFile.Write(to, new(DateTimeOffset.Now.AddDays(-2),
            [
                new(png, PlantCell.Width, PlantCell.Height, [nucleus]),
                new(png, PlantCell.Width, PlantCell.Height, [new Circle(new(1120, 640), 350, 290, "रिक्तिका", null)]),
            ]));
        }

        File.SetLastWriteTime(drawing, DateTime.Now.AddDays(-2));
    }
}
