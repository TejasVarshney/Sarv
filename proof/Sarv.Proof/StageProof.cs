using System.Collections.Concurrent;
using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Overlay;
using Sarv.Windows;

namespace Sarv.Proof;

/// <summary>Proves on the real screen that drawings stay on their spots, and what that costs.</summary>
internal static class StageProof
{
    // The same places as in the scrolling test of stage 0: glides and jumps, with how long each takes.
    private static readonly (int By, double Seconds)[] Steps =
        [(120, 0.15), (300, 0.4), (-240, 0.3), (700, 0), (500, 0.5), (-700, 0), (900, 0.8), (-60, 0.1), (-1520, 1.0), (800, 0), (800, 0), (-1600, 0.6)];

    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(0.7);

    private sealed record Moment(TimeSpan At, IReadOnlyList<DrawnItem> Items);

    public static async Task<int> SelfTest()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var (left, right) = (new RectD(30, 40, 900, 1040), new RectD(970, 40, 900, 1040));
        using var scrolling = new StageWindow.Remote(left, 5);
        using var still = new StageWindow.Remote(right, 6);
        using var windows = new StageWindows(scrolling.Handle, still.Handle);
        var costs = new StageCosts();
        using var stage = new DrawingStage(windows, m => costs.Counted(() => new GraphicsCaptureFrameSource(m)), new Settings(), TimeProvider.System);
        using var camera = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        var moments = new ConcurrentQueue<Moment>();
        stage.Changed += () => moments.Enqueue(new(Stopwatch.GetElapsedTime(0), stage.Items));
        await Task.Delay(500);

        await Scroll(report, stage, camera, monitor, windows, scrolling, left, right, moments, costs);
        await AskAgain(report, stage, camera, monitor, windows, scrolling, left, moments);
        await MoveWhileThinking(report, stage, camera, monitor, windows, scrolling, left);
        return report.ExitCode;
    }

    public static async Task<int> Soak()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var page = new StageWindow.Remote(monitor.Bounds, 7);
        using var windows = new StageWindows(page.Handle);
        var costs = new StageCosts();
        using var stage = new DrawingStage(windows, m => costs.Counted(() => new GraphicsCaptureFrameSource(m)), new Settings(), TimeProvider.System);
        var changes = 0;
        stage.Changed += () => Interlocked.Increment(ref changes);
        await Task.Delay(500);
        ScreenPicture picture;
        using (var camera = new ScreenCapture(m => new GraphicsCaptureFrameSource(m)))
        {
            picture = Take(camera, stage, monitor, windows);
        }

        var answer = Guid.NewGuid();
        stage.Begin(answer, picture);
        var random = new Random(4);
        await Task.WhenAll(Enumerable.Range(0, 50).Select(i =>
        {
            var at = new Pt(100 + (i % 10 * 170), 120 + (i / 10 * 210));
            return stage.DrawAsync(answer, (i % 3) switch
            {
                0 => (ScriptCommand)new Circle(at, 50, 40, $"Part {i}", null),
                1 => new Box(new(at.X - 50, at.Y - 30, 110, 60), i % 2 == 0, "भाग", null),
                _ => new Polyline(PolylineKind.Arrow, [at, new(at.X + 80, at.Y + random.Next(-60, 60))], false, null),
            }, default);
        }));
        stage.End(answer);
        report.Check("drawn", stage.Items.Count == 50 && stage.Items.All(i => i.State == DrawnState.Visible), $"{stage.Items.Count(i => i.State == DrawnState.Visible)} of 50 visible");

        // Ten seconds for what follows the drawing itself, then fifty at rest. Other programs may move on this screen, so
        // "at rest" is made by hand, and what their pictures cost is measured apart afterwards.
        (costs.IsStill, windows.IsStill) = (true, true);
        await Task.Delay(TimeSpan.FromSeconds(10));
        using var self = Process.GetCurrentProcess();
        var memory = self.PrivateMemorySize64;
        async Task<double> OfOneCore(int seconds)
        {
            var (frames, changed, used, clock) = (costs.Frames, changes, Environment.CpuUsage.TotalTime, Stopwatch.StartNew());
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            var share = (Environment.CpuUsage.TotalTime - used) / clock.Elapsed * 100;
            Report.Info("pictures", $"{(costs.Frames - frames) / clock.Elapsed.TotalSeconds:F1} read a second, {changes - changed} changes of the drawings, {share:F2}% of one core");
            return share;
        }

        var atRest = await OfOneCore(50);
        self.Refresh();
        report.Check("at rest", atRest < 0.5, $"{atRest:F2}% of one processor core over 50 s while nothing changes on the screen");
        report.Check("memory", self.PrivateMemorySize64 - memory < 5 << 20,
            $"{(self.PrivateMemorySize64 - memory) / 1048576.0:F1} MB more after a minute than after 10 s; {self.PrivateMemorySize64 >> 20} MB in all");
        (costs.IsStill, windows.IsStill) = (false, false);
        await Task.Delay(1000);
        Report.Info("others", "the same with whatever other programs move on this screen now:");
        await OfOneCore(10);
        report.Check("still there", stage.Items.All(i => i.State == DrawnState.Visible && i.Command.Area() == i.AsMade.Area()), $"{stage.Items.Count(i => i.State == DrawnState.Visible)} of 50 visible");
        return report.ExitCode;
    }

    private static async Task Scroll(
        Report report, DrawingStage stage, ScreenCapture camera, MonitorInfo monitor, StageWindows windows,
        StageWindow.Remote page, RectD left, RectD right, ConcurrentQueue<Moment> moments, StageCosts costs)
    {
        var answer = Guid.NewGuid();
        stage.Begin(answer, Take(camera, stage, monitor, windows));
        ScriptCommand[] On(RectD w) =>
        [
            new Circle(new(w.X + 300, w.Y + 420), 90, 40, "Nucleus केंद्रक", null),
            new Box(new(w.X + 120, w.Y + 560, 260, 60), true, "Highlight", null),
            new Underline(new(w.X + 420, w.Y + 700), new(w.X + 640, w.Y + 700), null),
        ];
        ScriptCommand[] all = [.. On(left), .. On(right)];
        await Task.WhenAll(all.Select(c => stage.DrawAsync(answer, c, default)));
        await stage.DrawAsync(answer, new PointedLabel("Cell wall", new(right.X + 600, right.Y + 300), new(right.X + 500, right.Y + 420)), default);
        stage.End(answer);
        await Task.Delay(400);
        moments.Clear();
        using var cost = costs.Start();

        var stops = new List<(int Position, TimeSpan At, bool? InkIsThere, bool StillInkIsThere)>();
        var position = 0;
        string? reason = null;
        foreach (var (by, seconds) in Steps)
        {
            position += by;
            var at = page.Scroll(position, seconds);
            await Task.Delay(Rest);
            var ring = new Pt(left.X + 300, left.Y + 420 - position);
            stops.Add((position, at, ring.Y - 60 > left.Y && ring.Y + 60 < left.Bottom ? HasRing(ring) : null, HasRing(new(right.X + 300, right.Y + 420))));
            if (!stops[^1].StillInkIsThere && OverlayState.Describe() is var state && state != reason)
            {
                // Mostly a window of another program that came in front: the test tracker does not know it.
                reason = state;
                Report.Info("no ink", $"page at {position}: {state}");
            }
        }

        cost.Tell();
        var rightStops = 0;
        var delays = new List<double>();
        foreach (var (stop, at, _, _) in stops)
        {
            bool IsRight(Moment m) => m.Items.Where(i => i.AsMade.Area()!.Value.X < left.Right).All(i =>
                i.Command == i.AsMade.Moved(new(0, -stop)) && i.State == (IsIn(left, i.Command) ? DrawnState.Visible : DrawnState.ScrolledAway));
            var seen = moments.Where(m => m.At < at + Rest).ToList();
            var isRight = seen.Count > 0 && IsRight(seen[^1]);
            rightStops += isRight ? 1 : 0;
            if (isRight)
            {
                // The first moment from which on it stayed right.
                var since = seen[seen.FindLastIndex(m => !IsRight(m)) + 1].At;
                delays.Add(Math.Max(0, (since - at).TotalMilliseconds));
            }
            else
            {
                Report.Info("wrong", $"page at {stop}: " + string.Join("; ", seen.LastOrDefault()?.Items.Take(3).Select(i => $"{i.State} at {i.Command.Area()!.Value.Y - i.AsMade.Area()!.Value.Y}") ?? ["nothing"]));
            }
        }

        report.Check("right place", rightStops == stops.Count, $"three drawings right at {rightStops} of {stops.Count} stops");
        if (delays.Count > 0)
        {
            report.Check("delay", delays.Max() <= 100, $"longest {delays.Max():F0} ms after the page stopped, median {delays.Order().ElementAt(delays.Count / 2):F0} ms");
        }

        var visible = stops.Where(s => s.InkIsThere is not null).ToList();
        report.Check("seen", visible.All(s => s.InkIsThere == true), $"the circle's ink is on the screen there at {visible.Count(s => s.InkIsThere == true)} of {visible.Count} stops that show it");
        var strays = moments.Count(m => m.Items.Any(i => i.AsMade.Area()!.Value.X > left.Right && (i.Command != i.AsMade || i.State != DrawnState.Visible)));
        report.Check("other window", strays == 0 && stops.All(s => s.StillInkIsThere), $"its drawings moved or changed in {strays} of {moments.Count} moments; ink seen at {stops.Count(s => s.StillInkIsThere)} of {stops.Count} stops");
    }

    /// <summary>
    /// The next question while drawings are there, a highlight among them. Our ink is left out of every picture for a
    /// moment then, also of those the pages are followed by.
    /// </summary>
    private static async Task AskAgain(
        Report report, DrawingStage stage, ScreenCapture camera, MonitorInfo monitor, StageWindows windows,
        StageWindow.Remote page, RectD left, ConcurrentQueue<Moment> moments)
    {
        const int times = 6;
        moments.Clear();
        for (var i = 0; i < times; i++)
        {
            Take(camera, stage, monitor, windows);
            await Task.Delay(200);
        }

        report.Check("next question", moments.IsEmpty && stage.Items.All(i => i.State == DrawnState.Visible),
            $"{moments.Count} changes of {stage.Items.Count} drawings during {times} pictures without them");
        Take(camera, stage, monitor, windows);
        page.Scroll(90, 0.1);
        await Task.Delay(400);
        var right = stage.Items.Where(i => i.AsMade.Area()!.Value.X < left.Right).Count(i => i.Command == i.AsMade.Moved(new(0, -90)) && i.State == DrawnState.Visible);
        report.Check("scrolls after it", right == 3, $"{right} of 3 drawings right after the page scrolled at once");
    }

    private static async Task MoveWhileThinking(
        Report report, DrawingStage stage, ScreenCapture camera, MonitorInfo monitor, StageWindows windows, StageWindow.Remote page, RectD left)
    {
        (string What, int From, int To, double Seconds, Pt Move)[] rounds =
        [
            ("glides on", 0, 260, 0.3, default), ("glides back", 900, 700, 0.3, default), ("jumps", 300, 640, 0, default),
            ("window moves", 640, 640, 0, new(40, 60)), ("scrolls and moves", 640, 480, 0.2, new(-20, 90)), ("scrolls a little", 480, 493, 0.1, default),
        ];
        var right = 0;
        foreach (var (what, from, to, seconds, move) in rounds)
        {
            stage.Clear();
            page.Move(new(left.X, left.Y));
            page.Scroll(from, 0);
            await Task.Delay(300);
            var answer = Guid.NewGuid();
            stage.Begin(answer, Take(camera, stage, monitor, windows));
            if (to != from)
            {
                page.Scroll(to, seconds);
            }

            if (move != default)
            {
                page.Move(new(left.X + move.X, left.Y + move.Y));
            }

            // First places count: a drawing that starts in the wrong place and is then put right is wrong too.
            var places = new ConcurrentQueue<Pt>();
            void Note()
            {
                if (stage.Items is [{ Command: Circle c }])
                {
                    places.Enqueue(c.Center);
                }
            }

            stage.Changed += Note;
            var asMade = new Circle(new(left.X + 300, left.Y + 560), 90, 40, null, null);
            await stage.DrawAsync(answer, asMade, default);
            await Task.Delay(200);
            stage.Changed -= Note;
            stage.End(answer);
            var expected = new Pt(asMade.Center.X + move.X, asMade.Center.Y + move.Y - (to - from));
            var isRight = !places.IsEmpty && places.All(p => p == expected) && stage.Items is [{ State: DrawnState.Visible }] && HasRing(expected);
            right += isRight ? 1 : 0;
            if (!isRight)
            {
                Report.Info("wrong", $"{what}: at {string.Join(", ", places.Distinct())} instead of {expected}, {stage.Items.FirstOrDefault()?.State}, ink seen there: {HasRing(expected)}");
            }
        }

        report.Check("while thinking", right == rounds.Length, $"{right} of {rounds.Length} rounds on the right spot from the first stroke");
    }

    private static bool IsIn(RectD window, ScriptCommand command)
    {
        // As the stage counts: a line has some height, and touching the edge is not enough.
        var area = command.Area()!.Value;
        return area.Inflate(area.Height == 0 ? 5 : 0).Intersect(window).Width > 0;
    }

    private static ScreenPicture Take(ScreenCapture camera, DrawingStage stage, MonitorInfo monitor, StageWindows windows)
    {
        var frame = camera.CaptureWithout(stage, monitor);
        var map = PixelMap.For(monitor);
        return new(new([], map.ImageWidth, map.ImageHeight), map, monitor, frame.ToGray(0, 0, frame.Width, frame.Height), windows.All(), Task.FromResult<byte[]>([]));
    }

    /// <summary>Whether our ink is where the left and the right edge of a circle of 90 by 40 at this place should be.</summary>
    private static bool HasRing(Pt centre) => new[] { -90, 90 }.All(edge => Enumerable.Range(-9, 19).Any(off =>
        ScreenPixels.At(new(centre.X + edge + off, centre.Y)) is { R: > 200, G: < 130, B: > 70 and < 170 }));

    private sealed class Settings : ISettingsStore
    {
        public event Action<SarvSettings>? Changed
        {
            add { }
            remove { }
        }

        public SarvSettings Current { get; } = new() { DrawingsFollow = true };

        public void Save(SarvSettings settings) => throw new NotSupportedException();
    }
}
