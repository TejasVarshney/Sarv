using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Proof.Island;
using Sarv.Windows;
using Windows.Win32;

namespace Sarv.Proof.Boards;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>
/// Saves pictures of the blackboard, and loses its graphics card, while it is beside every monitor. The owner can go on
/// working.
/// </summary>
internal static class BoardPictures
{
    /// <param name="only">"hand" leaves out everything but <see cref="HandPictures"/>, "export" everything but <see cref="ExportPictures"/>.</param>
    public static int Run(string? only)
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        Report.Info("monitor", $"{monitor.Bounds.Width}x{monitor.Bounds.Height} at {monitor.Scale:P0}");
        var folder = Pictures.Folder("board");
        if (only is not null)
        {
            (only == "hand" ? (Action<MonitorInfo, string, Report>)HandPictures.Run : ExportPictures.Run)(monitor, folder, report);
            Report.Info("folder", folder);
            return report.ExitCode;
        }

        using var app = new RemoteBoard("--apart");
        using var watch = new Watch(app.ProcessId);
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

        KeptBoardsProof.Run(monitor, folder, report);
        HandPictures.Run(monitor, folder, report);
        ExportPictures.Run(monitor, folder, report);
        Report.Info("folder", folder);
        return report.ExitCode;
    }

    private static void TakeAll(RemoteBoard app, MonitorInfo monitor, string folder, Report report)
    {
        var memory = app.Memory;
        app.Ask("get-ready");
        app.WaitUntilStill(20);
        app.Ask($"open {PlantCell.File}");
        app.WaitUntilStill(5);

        // The front belongs to another window here, so all windows are looked through.
        var costs = app.Ask("escape-costs").Split(' ');
        report.Check("whose-Esc", double.Parse(costs[0], System.Globalization.CultureInfo.InvariantCulture) < 2, $"at a press of Esc the keyboard waits {costs[0]} ms for the answer, at most {costs[1]}, goal 2");
        using var pictures = new WindowPicture(IslandNative.WindowsOf(app.ProcessId).Single().Window, monitor);

        FillsTwoPages();
        Save("dark-page-2");
        app.Ask("page 1");
        Save("dark-page-1");
        ComesBack();
        IsChanged();
        PicturesArrive();
        app.Ask("light on");
        Save("light-page-1");
        app.Ask("zoom 2");
        app.Ask("down 300");
        Save("light-closer");
        app.Ask("zoom 0.5");
        app.Ask("page 2");
        Save("light-page-2");

        HoldsMany();
        Save("light-60-blocks");
        app.Ask("zoom 0.2");
        app.Ask("page 1");
        Save("light-far");
        app.Ask("light off");
        Save("dark-far");

        var closing = Closes();
        report.Check("closes", closing < 2000, $"gone after {closing} ms");
        LetsGo();

        long Closes()
        {
            app.Ask("close");
            var clock = Stopwatch.StartNew();
            while (IslandNative.WindowsOf(app.ProcessId).Count > 0 && clock.ElapsedMilliseconds < 2000)
            {
                Thread.Sleep(5);
            }

            return clock.ElapsedMilliseconds;
        }

        double Opens()
        {
            var clock = Stopwatch.StartNew();
            app.Ask("open");
            app.WaitUntilStill(5);
            return clock.Elapsed.TotalMilliseconds;
        }

        void LetsGo()
        {
            var (kept, warm) = (More(), Opens());
            Thread.Sleep(600);
            var before = pictures.Take();

            // Two minutes, only quicker.
            app.Ask("keep-graphics 1");
            Closes();
            Thread.Sleep(3000);
            var (left, cold) = (More(), Opens());
            Thread.Sleep(600);
            var after = pictures.Take();
            report.Check("lets-go", left < 125 && left < kept - 40, $"closed with 60 blocks, {kept:F0} MB more than the empty app; {left:F0} once the graphics card is let go of, goal 125");
            report.Check("opens-again", cold < 600 && before is not null && after is not null && after.Pixels.AsSpan().SequenceEqual(before.Pixels),
                $"the same picture, first frame after {cold:F0} ms, {warm:F0} when nothing was let go of");
            Closes();

            double More() => (app.Memory - memory) / 1e6;
        }

        void Save(string name)
        {
            // Until it has come to rest. The longest movement of the board takes 400 ms.
            Thread.Sleep(600);
            SaveNow(name);
        }

        void SaveNow(string name)
        {
            var picture = pictures.Take();
            picture?.Save(Path.Combine(folder, $"{name}.png"));
            report.Check("picture", picture is not null, picture is null ? $"{name}: Windows gave none" : $"{name}.png");
        }

        void FillsTwoPages()
        {
            var (sketch, others) = (BlocksProof.Contents.OfType<Sketch>().Single(), BlocksProof.Contents.Where(c => c is not (Sketch or Picture)));
            foreach (var content in others)
            {
                app.Ask($"add {ScriptWriter.Line(content)}");
            }

            app.Ask("draw");
            app.Ask("keep");
            Thread.Sleep(400);
            app.Ask($"write {ScriptWriter.Line(sketch)}");

            // In the middle of a circle.
            Thread.Sleep(2450);
            SaveNow("dark-writing");
            app.Ask("finish");
            app.WaitUntilStill(3);
        }

        void IsChanged()
        {
            // The student's stroke is on the first block, and stays.
            app.Ask("ask");
            app.Ask($"write {ScriptWriter.Line(new Change("b1", new BoardText(BoardTextKind.Heading, "Food from light")))}");
            app.Ask($"write {ScriptWriter.Line(new Change("b3", new BoardText(BoardTextKind.Note, "पौधे प्रकाश से भोजन बनाते हैं")))}");
            Thread.Sleep(80);
            SaveNow("dark-wiping");
            app.WaitUntilStill(10);
            Save("dark-changed");
            app.Ask("undo");
            app.Ask("undo");
            Save("dark-changed-undone");
        }

        void ComesBack()
        {
            var before = pictures.Take();
            var painted = app.Ask("painted");
            app.Ask("lose");
            var clock = Stopwatch.StartNew();

            // The old picture stays until the new one is there, so a picture counts only once something was drawn.
            while (app.Ask("painted") == painted && clock.ElapsedMilliseconds < 3000)
            {
                Thread.Sleep(5);
            }

            var (drawn, same) = (clock.ElapsedMilliseconds, (long?)null);
            Crop? after = null;
            while (before is not null && same is null && clock.ElapsedMilliseconds < 3000)
            {
                after = pictures.Take();
                same = after is not null && after.Pixels.AsSpan().SequenceEqual(before.Pixels) ? clock.ElapsedMilliseconds : null;
            }

            after?.Save(Path.Combine(folder, "dark-after-reset.png"));
            report.Check("reset", same <= 2000, $"drawn again after {drawn} ms; the same picture, pixel by pixel, after {(same is null ? "more than 3000" : same)} ms, goal 2000");
        }

        void PicturesArrive()
        {
            app.Ask("ask");
            app.Ask($"write {ScriptWriter.Line(new Picture("Nowhere", "What this would show is only said in words"))}");
            app.Ask($"write {ScriptWriter.Line(new Picture("Plant cell", "A plant cell"))}");
            app.Ask($"write {ScriptWriter.Line(new BoardText(BoardTextKind.Note, "The writing goes on meanwhile"))}");
            var clock = Stopwatch.StartNew();
            app.WaitUntilStill(25);
            Report.Info("writing", $"two frames with captions and a note in {clock.Elapsed.TotalSeconds:F1} s, while nothing was found");
            Save("dark-picture-wanted");
            app.Ask("found");
            Save("dark-picture-missing");
            app.Ask($"found {PlantCell.File}");
            Thread.Sleep(120);
            SaveNow("dark-picture-comes");
            Save("dark-picture-there");
        }

        void HoldsMany()
        {
            app.AddUntil(59);
            app.Ask("ask");
            app.Ask($"write {ScriptWriter.Line(new BoardText(BoardTextKind.Note, "Sixty blocks are on this board"))}");
            app.WaitUntilStill(5);
            var more = (app.Memory - memory) / 1e6;
            report.Check("memory", app.Ask("blocks") == "60" && more < 250, $"{more:F0} MB more with the board open and 60 blocks, goal 250");
        }
    }

    /// <summary>Looks all the time whether anything of the program could be noticed.</summary>
    internal sealed class Watch : IDisposable
    {
        private readonly int _process;
        private readonly Thread _thread;
        private readonly RectD[] _monitors = [.. Monitors.All().Select(m => m.Bounds)];
        private volatile bool _isOver;
        private volatile bool _isStopped;
        private int _looks;
        private string? _seen;

        public Watch(int process)
        {
            _process = process;
            _thread = new(Look) { IsBackground = true };
            _thread.Start();
        }

        public bool HasStoppedIt => _isStopped;

        public void Check(Report report)
        {
            Dispose();
            report.Check("unnoticed", _seen is null && _looks > 0, _seen ?? $"on no monitor, not in the taskbar and never in front, in {_looks} looks");
        }

        public void Dispose()
        {
            _isOver = true;
            _thread.Join();
        }

        private void Look()
        {
            for (; !_isOver; Thread.Sleep(2), _looks++)
            {
                IslandNative.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), out var front);
                if (front == _process)
                {
                    // At once, because what the owner types goes to it.
                    _seen = "it came to the front, and was stopped";
                    using var program = Process.GetProcessById(_process);
                    _isStopped = true;
                    program.Kill();
                    return;
                }

                foreach (var (window, name, _) in IslandNative.WindowsOf(_process))
                {
                    if (IslandNative.VisiblePart(window) is not { } place || IslandNative.IsSeeThrough(window))
                    {
                        continue;
                    }

                    if (_monitors.Any(m => m.Intersect(place).Width > 0))
                    {
                        _seen ??= $"{name} was on a monitor, at {place}";
                    }

                    if (IslandNative.IsInTaskbar(window))
                    {
                        _seen ??= $"{name} was in the taskbar";
                    }
                }
            }
        }
    }
}
