using System.Globalization;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Proof.Island;

namespace Sarv.Proof.Boards;

/// <summary>
/// The student's own hand: the toolbar, a chosen block, the text box and strokes. As with <see cref="BoardPictures"/>,
/// nothing of it can be seen on the screen, and the mouse and the keyboard stay as they are: what they would do is said to
/// the board in plain values, and the real text box is filled as a screen reader does.
/// </summary>
internal static class HandPictures
{
    private const string Box = "Write here";

    private static readonly ScriptCommand[] Blocks =
    [
        new BoardText(BoardTextKind.Heading, "Photosynthesis"),
        new BoardText(BoardTextKind.Note, "Plants make their own food from light, water and air"),
        new BoardText(BoardTextKind.Fact, "One large tree gives enough oxygen for four people"),
        new Definition("Chlorophyll", "The green colour in a leaf that catches the light"),
        new Steps(["Light falls on the leaf", "Water is split, and oxygen leaves", "Sugar is made"]),
        new Formula(@"6\,\text{CO}_2 + 6\,\text{H}_2\text{O} \rightarrow \text{C}_6\text{H}_{12}\text{O}_6 + 6\,\text{O}_2", "light gives the energy"),
    ];

    public static void Run(MonitorInfo monitor, string folder, Report report)
    {
        using var app = new RemoteBoard("--apart");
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
        app.Ask("open");
        app.WaitUntilStill(5);
        var window = IslandNative.WindowsOf(app.ProcessId).Single().Window;
        using var pictures = new WindowPicture(window, monitor);
        var reader = new Reader(window);
        var chalkNow = "";
        foreach (var chalk in new[] { "dark", "light" })
        {
            chalkNow = chalk;
            app.Ask(chalk == "light" ? "light on" : "light off");
            foreach (var block in Blocks)
            {
                app.Ask($"add {ScriptWriter.Line(block)}");
            }

            Save("toolbar");
            Click(On(2));
            Save("chosen");

            // The same text, first in the box and then in chalk. Nothing of it may jump.
            Click(On(1), "double");
            report.Check("text-box", reader.Write(Box, "Plants make sugar from light, water and the carbon dioxide that they take from the air"),
                $"{chalk}: the real text box takes a text; the board has heard: {app.Ask("typed")}");
            Save("text-english");
            Click(Beside());
            Save("text-english-kept");

            Click(Beside(), "double");
            Save("text-empty");
            reader.Write(Box, "सूर्य का प्रकाश पत्ती पर पड़ता है, और उससे शर्करा बनती है।");
            Save("text-hindi");
            app.Ask("hand keep");
            app.Ask("hand select");
            Save("text-hindi-kept");

            Click(On(4), "double");
            Save("text-steps");
            app.Ask("hand leave");
            Draw(chalk);
            Save("strokes");
            app.Ask("undo");
            app.Ask("hand select");
            app.Ask("zoom 2");
            Click(On(0), "double");
            Save("text-closer");
            app.Ask("hand leave");
            Report.Info("names", string.Join(" | ", reader.Names().Distinct().Take(8)));
            report.Check("buttons", reader.Press("Pen") && Settles(() => app.Ask("tool") == "Pen") && reader.Press("Pen") && Settles(() => app.Ask("tool") == "Select")
                && reader.Press("Undo") && reader.Press("New") && Settles(() => app.Ask("blocks") == "0"), $"{chalk}: pen, undo and a new board, pressed as a screen reader does");
        }

        StepsBack();
        TallText();
        Times();
        app.Ask("close");

        (double X, double Y) On(int block)
        {
            var area = app.Ask($"where {block}").Split(' ').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToList();
            return (area[0] + 20, area[1] + 20);
        }

        (double X, double Y) Beside() => (720, 420);

        void Hand(string what, double x, double y, string more = "") => app.Ask(string.Create(CultureInfo.InvariantCulture, $"hand {what} {x} {y}{more}"));

        void Click((double X, double Y) at, string what = "")
        {
            Hand("down", at.X, at.Y);
            Hand("up", at.X, at.Y);
            if (what.Length > 0)
            {
                Hand(what, at.X, at.Y);
            }
        }

        // A ring with a pen that feels how hard it is pressed, an arrow with the mouse, and a line below a word.
        void Draw(string chalk)
        {
            app.Ask("hand pen");
            var (x, y) = On(2);
            Line(x + 82, y + 15, i => (Math.Cos((i * 0.13) - 2) * 66, Math.Sin((i * 0.13) - 2) * (19 + (i * 0.05))), 54, i => 0.2 + (0.6 * Math.Abs(Math.Sin(i * 0.065))));
            Line(x + 305, y + 28, i => (i * 4, Math.Sin(i / 2.0) * 1.5), 18, null);
            Line(x + 392, y + 36, i => (i * 7, (i * 5.2) - (i * i * 0.07)), 30, null);
            Line(x + 578, y + 126, i => (i < 8 ? i * 2.6 : 20.8, i < 8 ? i * 4.4 : 35.2 - ((i - 8) * 4.2)), 16, null);
            var (left, top) = On(0);
            Line(left + 30, top + 34, i => (i * 5, 6 * Math.Sin(i / 2.5)), 40, i => i / 40.0);
            report.Check("strokes", app.Ask("strokes") == "4", $"{chalk}: four strokes are on their blocks, and one is beside them");
        }

        void Line(double x, double y, Func<int, (double X, double Y)> at, int count, Func<int, double>? pressure)
        {
            string Hard(int i) => pressure is null ? "" : string.Create(CultureInfo.InvariantCulture, $" {pressure(i)}");
            Hand("down", x + at(0).X, y + at(0).Y, Hard(0));
            for (var i = 1; i < count; i++)
            {
                Hand("move", x + at(i).X, y + at(i).Y, Hard(i));
            }

            Hand("up", x + at(count - 1).X, y + at(count - 1).Y);
        }

        void StepsBack()
        {
            app.Ask("light off");
            app.Ask("ask");
            app.Ask($"write {ScriptWriter.Line(BlocksProof.Contents.OfType<Sketch>().Single())}");
            Thread.Sleep(2600);
            SaveNow("dark-toolbar-away");
            app.WaitUntilStill(10);
        }

        // Taller than the window: its last line with the cursor is in sight, and then its first again.
        void TallText()
        {
            app.Ask("light off");
            chalkNow = "dark";
            reader.Press("New");
            report.Check("new", Settles(() => app.Ask("blocks") == "0"), "a board without a block");
            Click((200, 300), "double");
            reader.Write(Box, string.Join('\r', Enumerable.Range(1, 40).Select(i => $"This is line {i} of a long text")) + "\r");
            report.Check("cursor", reader.PutCursor(Box, atEnd: true), "goes to the end of the text, as a screen reader puts it there");
            Save("text-tall-end");
            reader.PutCursor(Box, atEnd: false);
            Save("text-tall-beginning");
            app.Ask("hand leave");
            app.Ask("undo");
            report.Check("after-escape", app.Ask("typed").StartsWith("This is line 1 of", StringComparison.Ordinal), "an undo right after leaving the text box brings its words back");
            app.Ask("hand leave");
        }

        void Times()
        {
            app.AddUntil(60);
            Thread.Sleep(600);
            var t = app.Ask("hand-costs").Split(' ');
            var all = t.Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToList();
            report.Check("pen", all[3] <= 16.7, $"60 blocks, a stroke of 4000 points: drawn {t[0]} ms after the pen moved, at most {t[1]}; at its end {t[2]}, at most {t[3]}, goal 16.7; when it is lifted {t[4]}");
            report.Check("drag", all[6] <= 16.7, $"60 blocks, one of them dragged: drawn after {t[5]} ms, at most {t[6]}, goal 16.7; when it is let go {t[7]}");
            SaveNow("dark-long-stroke");
        }

        void Save(string name)
        {
            Thread.Sleep(500);
            SaveNow($"{chalkNow}-hand-{name}");
        }

        void SaveNow(string name)
        {
            var picture = pictures.Take();
            picture?.Save(Path.Combine(folder, $"{name}.png"));
            report.Check("picture", picture is not null, picture is null ? $"{name}: Windows gave none" : $"{name}.png");
        }

        static bool Settles(Func<bool> happens) => SpinWait.SpinUntil(happens, 2000);
    }
}
