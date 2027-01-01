using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Proof.Island;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace Sarv.Proof.Boards;

/// <summary>
/// The button for exporting, the choice, and the files, in a folder of our own. As with <see cref="BoardPictures"/>, nothing
/// of it can be seen on the screen.
/// </summary>
internal static class ExportPictures
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "export-test"));

    public static void Run(MonitorInfo monitor, string folder, Report report)
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true); // from an earlier run of this check
        }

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
        var empty = app.Memory;
        app.Ask("get-ready");
        app.WaitUntilStill(20);
        app.Ask("open");
        app.WaitUntilStill(5);
        var window = IslandNative.WindowsOf(app.ProcessId).Single().Window;
        using var pictures = new WindowPicture(window, monitor);
        var reader = new Reader(window);
        report.Check("no-export", reader.Names("Export").Count == 0, "on an empty board there is no button for it");

        app.Ask($"add {ScriptWriter.Line(new BoardText(BoardTextKind.Heading, "प्रकाश संश्लेषण: how?"))}");
        app.AddUntil(13);
        app.Ask($"found {PlantCell.File}");
        app.Ask("draw");

        // One block below all pages, and one beside them.
        app.Ask("pin b4 300 2300");
        app.Ask("pin b6 1560 500");
        Save("dark-toolbar-export");
        report.Check("button", reader.Press("Export") && Settles(() => reader.Names("PDF").Count > 0), $"the button brings the choice: {string.Join(" | ", reader.Names().Distinct().Take(8))}");
        Save("dark-export-choice");
        report.Check("button-again", reader.Press("Export") && Settles(() => reader.Names("PDF").Count == 0), "the same button takes it away");

        var pdf = Export("PDF", "one file");
        var png = Export("Picture", "one for each page");
        app.Ask("light on");
        reader.Press("Export");
        Settles(() => reader.Names("PDF").Count > 0);
        Save("light-export-choice");
        reader.Press("Export");
        Settles(() => reader.Names("PDF").Count == 0);
        var light = Export("Picture", "the same, light");
        var all = Directory.GetFiles(Path.GetDirectoryName(pdf)!).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        report.Check("files", all.Count == 7 && png != light, string.Join(" | ", all));
        ReadPdf(pdf, folder, report).GetAwaiter().GetResult();
        foreach (var (i, file) in Directory.GetFiles(Path.GetDirectoryName(png)!, "*.png").Order(StringComparer.Ordinal).Index())
        {
            File.Copy(file, Path.Combine(folder, $"export-{i + 1}.png"), overwrite: true);
        }

        GoesOnMeanwhile();
        app.Ask("close");

        string Export(string name, string what)
        {
            var clock = Stopwatch.StartNew();
            reader.Press("Export");
            Settles(() => reader.Names(name).Count > 0);
            reader.Press($"{name},");
            var (told, at) = Wait();
            report.Check("export", told == "Exported" && File.Exists(at), $"{name}, {what}: {told}, {(at.Length > 0 ? Path.GetFileName(at) : "no file")}, {clock.ElapsedMilliseconds} ms after the button");
            return at;
        }

        (string Told, string Path) Wait()
        {
            var said = "";
            SpinWait.SpinUntil(() => (said = app.Ask("exported")).Length > 0, 30_000);
            return said.Split('|') is [var told, var path] ? (told, path) : ("nothing", "");
        }

        // A large board, while the teacher writes on.
        void GoesOnMeanwhile()
        {
            app.AddUntil(60);

            // The first picture came at the beginning.
            for (var i = Enumerable.Range(0, 60).Count(b => BlocksProof.Contents[b % BlocksProof.Contents.Length] is Picture); i > 1; i--)
            {
                app.Ask($"found {PlantCell.File}");
            }

            app.WaitUntilStill(20);

            // The exports before this one can leave about 100 MB for .NET to clear away some time. This is about one export.
            app.Ask("tidy");
            app.Ask("ask");
            app.Ask($"write {ScriptWriter.Line(BlocksProof.Contents.OfType<Sketch>().Single())}");
            Thread.Sleep(300);
            app.Ask("frames");
            Thread.Sleep(1500);
            var before = app.Frames().Order().ToList();
            var memory = app.Memory;
            var clock = Stopwatch.StartNew();
            app.Ask("export Pdf");
            var answer = clock.ElapsedMilliseconds;
            var most = 0L;
            var said = "";
            while (said.Length == 0 && clock.Elapsed.TotalSeconds < 30)
            {
                most = Math.Max(most, app.Memory);
                said = app.Ask("exported");
                Thread.Sleep(20);
            }

            var took = clock.Elapsed;
            var during = app.Frames().Order().ToList();
            report.Check("meanwhile", said.StartsWith("Exported", StringComparison.Ordinal) && At95(during) <= 17.5 && answer < 100,
                $"60 blocks as a PDF of {new FileInfo(said.Split('|')[^1]).Length / 1e6:F1} MB in {took.TotalSeconds:F1} s, {(most - memory) / 1e6:F0} MB more for that time; the window answers after {answer} ms; "
                + $"95% of the gaps between frames {At95(during):F1} ms, longest {during.LastOrDefault():F1}, goal 17.5 (before it {At95(before):F1}, longest {before.LastOrDefault():F1})");

            // The goal of 250 MB is for an open board. Drawing it a second time needs more, for half a second.
            report.Check("memory", (most - empty) / 1e6 < 400, $"{(most - empty) / 1e6:F0} MB more than the app before its board was ever opened, at the most during this export, limit 400 for that moment; {(memory - empty) / 1e6:F0} right before it, where the goal of 250 for an open board counts");

            // What an export leaves behind would add up.
            long After(int exports)
            {
                for (var i = 0; i < exports; i++)
                {
                    app.Ask("export Pdf");
                    Wait();
                }

                return app.Memory;
            }

            var (few, many) = (After(3), After(10));
            report.Check("again and again", (many - few) / 1e6 < 50, $"10 more exports of this board leave {(many - few) / 1e6:F0} MB more behind, goal 50; {(many - empty) / 1e6:F0} MB more than the empty app at the end");
            app.WaitUntilStill(10);
        }

        static double At95(List<double> gaps) => gaps.Count == 0 ? double.NaN : gaps[(int)(gaps.Count * 0.95)];

        static bool Settles(Func<bool> happens) => SpinWait.SpinUntil(happens, 2000);

        void Save(string name)
        {
            Thread.Sleep(600);
            var picture = pictures.Take();
            picture?.Save(Path.Combine(folder, $"{name}.png"));
            report.Check("picture", picture is not null, picture is null ? $"{name}: Windows gave none" : $"{name}.png");
        }
    }

    /// <summary>As Windows' own reader for PDFs shows it.</summary>
    private static async Task ReadPdf(string file, string folder, Report report)
    {
        using var from = File.OpenRead(file);
        var pdf = await PdfDocument.LoadFromStreamAsync(from.AsRandomAccessStream());
        var sizes = new List<string>();
        for (var i = 0u; i < pdf.PageCount; i++)
        {
            using var page = pdf.GetPage(i);
            sizes.Add($"{page.Size.Width:F0}x{page.Size.Height:F0}");
            using var drawn = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(drawn, new() { DestinationWidth = 1600 });
            using var to = File.Create(Path.Combine(folder, $"export-pdf-{i + 1}.png"));
            await drawn.AsStreamForRead().CopyToAsync(to);
        }

        report.Check("pdf", pdf.PageCount == 3, $"{pdf.PageCount} pages of {string.Join(", ", sizes)} (A4 is 1123 long), {from.Length / 1e6:F1} MB");
    }
}
