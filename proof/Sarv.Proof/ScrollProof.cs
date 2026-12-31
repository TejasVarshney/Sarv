using System.Diagnostics;
using System.Drawing;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;
using Sarv.Overlay;
using Sarv.Windows;
using Vortice.Direct2D1;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof;

/// <summary>Proves that a drawing stays on its spot while the page below scrolls.</summary>
internal static class ScrollProof
{
    private const int Radius = 60;
    private const int InkWidth = 6;
    private const int SideMargin = 160;
    private static readonly TimeSpan StillFor = TimeSpan.FromMilliseconds(250);

    /// <summary>One moment at which the circle was drawn somewhere new or changed state.</summary>
    private sealed record Moment(TimeSpan Composed, TimeSpan Drawn, Pt Offset, FollowState State, double EstimateMs);

    /// <param name="Off">How far below the circle the marked picture really is, or null when it is nowhere near.</param>
    private sealed record SpotCheck(Pt Offset, int? Off, double Alike)
    {
        public override string ToString() => Off is { } off ? $"{off} px from the circle ({Alike:P0} alike)" : $"looks different now ({Alike:P0} alike)";
    }

    public static int SelfTest()
    {
        var report = new Report();
        using var page = new TestWindow.Remote(TestPicture.Page);
        Thread.Sleep(600);
        var bounds = WindowBounds((HWND)page.Handle);
        var moments = Follow(bounds, new Pt(bounds.X + 420, bounds.Y + 500), TimeSpan.FromSeconds(19), out var checks);

        // Every stop is known, so each can be checked: was the circle at the right offset, and how soon?
        var stops = page.Stops.ToArray();
        int right = 0, wrong = 0, lost = 0;
        var delays = new List<double>();
        for (var i = 0; i < stops.Length; i++)
        {
            var (position, at) = stops[i];
            var last = moments.LastOrDefault(m => m.Drawn < at + TestPage.Pause);
            if (last is null || last.State == FollowState.Lost)
            {
                lost++;
                Report.Info("lost", $"stop {i + 1}, page at {position}; last seen at {-last?.Offset.Y} {(last?.Drawn - at)?.TotalMilliseconds:F0} ms after the stop");
            }
            else if (last.Offset == new Pt(0, -position))
            {
                right++;
                delays.Add(Math.Max(0, (last.Drawn - at).TotalMilliseconds));
                if (delays[^1] > 50)
                {
                    Report.Info("slow", $"stop {i + 1}, page at {position}: composed +{(last.Composed - at).TotalMilliseconds:F0} ms, drawn +{delays[^1]:F0} ms, search {last.EstimateMs:F0} ms");
                }
            }
            else
            {
                wrong++;
                Report.Info("wrong place", $"page at {position}, circle at {-last.Offset.Y} ({last.State})");
            }
        }

        report.Check("right place", right == stops.Length && right > 0, $"{right} of {stops.Length} stops right, {wrong} wrong, {lost} lost");
        report.Check("spot check", checks.Count > 0 && checks.All(c => c.Off == 0), $"the marked picture was exactly inside the circle at {checks.Count(c => c.Off == 0)} of {checks.Count} stops");
        if (delays.Count > 0)
        {
            report.Check("delay", delays.Max() <= 100, $"longest {delays.Max():F0} ms after the page stopped, median {Middle(delays):F0} ms");
        }

        var estimates = moments.Select(m => m.EstimateMs).ToList();
        report.Check("estimate", Middle(estimates) <= 25, $"median {Middle(estimates):F1} ms to find the shift, longest {estimates.Max():F1} ms");
        return report.ExitCode;
    }

    public static int Run(TimeSpan duration)
    {
        var (window, pointer) = WaitForPointerToRest();
        if (window.IsNull)
        {
            Console.WriteLine("The pointer did not come to rest on another window within a minute.");
            return 1;
        }

        Report.Info("following", ProgramOf(window));
        var moments = Follow(WindowBounds(window), new Pt(pointer.X, pointer.Y), duration, out var checks);

        // A stop is a new place that then stayed put for a while.
        var settled = moments.Where((m, i) => i + 1 == moments.Count || moments[i + 1].Drawn - m.Drawn > StillFor).ToList();
        var following = settled.Where(m => m.State != FollowState.Lost).ToList();
        Console.WriteLine();
        Report.Info("stops", $"{settled.Count}: {settled.Count(m => m.State == FollowState.Following)} on the spot, "
            + $"{settled.Count(m => m.State == FollowState.OffScreen)} scrolled out of sight, {settled.Count(m => m.State == FollowState.Lost)} lost");
        foreach (var check in checks)
        {
            Report.Info("stop", $"page moved {check.Offset.Y} px: {check}");
        }

        Report.Info("spot check", $"the marked picture was exactly inside the circle at {checks.Count(c => c.Off == 0)} of {checks.Count} stops");
        if (following.Count > 0)
        {
            var delays = following.Select(m => (m.Drawn - m.Composed).TotalMilliseconds).ToList();
            Report.Info("delay", $"longest {delays.Max():F0} ms from the page stopping to the circle drawn, median {Middle(delays):F0} ms");
        }

        if (moments.Count > 0)
        {
            Report.Info("estimate", $"median {Middle(moments.Select(m => m.EstimateMs).ToList()):F1} ms to find the shift");
        }

        return 0;
    }

    private static List<Moment> Follow(RectD window, Pt spot, TimeSpan duration, out List<SpotCheck> checks)
    {
        var monitor = Monitors.All().Single(m => m.Bounds.Contains(spot));
        var visible = window.Intersect(monitor.Bounds);
        var left = (int)Math.Max(visible.X, spot.X - Radius - SideMargin);
        var right = (int)Math.Min(visible.Right, spot.X + Radius + SideMargin);
        var (top, width, height) = ((int)visible.Y, right - left, (int)visible.Height);

        using var source = new GraphicsCaptureFrameSource(monitor);
        if (source.TryNext(TimeSpan.FromSeconds(5), out var firstFrame) != FrameStatus.Ok)
        {
            throw new ScreenUnavailableException("No picture of the screen came.");
        }

        GrayFrame Region(CapturedFrame f) => f.ToGray(left - (int)monitor.Bounds.X, top - (int)monitor.Bounds.Y, width, height);
        var centre = new Pt(spot.X - left, spot.Y - top);
        var first = Region(firstFrame!);
        var follower = new ScrollFollower(first, new RectD(centre.X - Radius, centre.Y - Radius, Radius * 2, Radius * 2));

        using var overlay = new OverlayWindow(monitor);
        void Draw(Pt offset, FollowState state) => overlay.Render(context =>
        {
            if (state == FollowState.OffScreen)
            {
                return;
            }

            using var brush = context.CreateSolidColorBrush(new Vortice.Mathematics.Color4(1, 0, 1, 1));
            brush.Opacity = state == FollowState.Lost ? 0.25f : 1;
            var at = new Vector2((float)(spot.X + offset.X - monitor.Bounds.X), (float)(spot.Y + offset.Y - monitor.Bounds.Y));
            context.DrawEllipse(new Ellipse(at, Radius, Radius), brush, InkWidth);
        });

        Draw(default, FollowState.Following);
        overlay.Show();

        // Pictures can still show the circle where it was a moment ago, so recent places are ignored too.
        var places = new List<(TimeSpan Until, Pt Offset)> { (TimeSpan.MaxValue, default) };
        var moments = new List<Moment>();
        checks = [];
        var checkedMoment = -1;
        (TimeSpan ComposedAt, GrayFrame Region)? latest = null;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < duration)
        {
            var now = Stopwatch.GetElapsedTime(0);
            if (moments.Count - 1 > checkedMoment && moments[^1].State == FollowState.Following && now - moments[^1].Drawn > StillFor
                && latest is var (composedAt, page) && composedAt > moments[^1].Drawn)
            {
                checkedMoment = moments.Count - 1;
                if (CheckSpot(first, page, centre, moments[^1].Offset) is { } check)
                {
                    checks.Add(check);
                }
            }

            if (source.TryNext(TimeSpan.FromMilliseconds(100), out var frame) != FrameStatus.Ok)
            {
                continue;
            }

            places.RemoveAll(p => p.Until < frame!.ComposedAt);
            var region = Region(frame!);
            latest = (frame!.ComposedAt, region);
            var ignore = new bool[region.Pixels.Length];
            foreach (var (_, place) in places)
            {
                MarkRing(ignore, width, height, centre.X + place.X, centre.Y + place.Y);
            }

            var estimate = Stopwatch.StartNew();
            var before = (follower.Offset, follower.State);
            var state = follower.Update(region with { Ignore = ignore });
            estimate.Stop();
            if (before == (follower.Offset, state))
            {
                continue;
            }

            Draw(follower.Offset, state);
            var drawn = Stopwatch.GetElapsedTime(0);
            places[^1] = (drawn + TimeSpan.FromMilliseconds(60), places[^1].Offset);
            places.Add((TimeSpan.MaxValue, follower.Offset));
            moments.Add(new(frame!.ComposedAt, drawn, follower.Offset, state, estimate.Elapsed.TotalMilliseconds));
        }

        return moments;
    }

    private static void MarkRing(bool[] ignore, int width, int height, double cx, double cy)
    {
        const int reach = Radius + InkWidth;
        for (var y = Math.Max(0, (int)cy - reach); y < Math.Min(height, cy + reach); y++)
        {
            for (var x = Math.Max(0, (int)cx - reach); x < Math.Min(width, cx + reach); x++)
            {
                var distance = Math.Sqrt(((x - cx) * (x - cx)) + ((y - cy) * (y - cy)));
                ignore[(y * width) + x] |= Math.Abs(distance - Radius) < InkWidth;
            }
        }
    }

    /// <summary>
    /// Looks for the marked picture near the circle, as a check that does not depend on the estimator. Only pixels
    /// that stand out from the background count. Null when the spot is partly out of sight or has nothing on it.
    /// </summary>
    private static SpotCheck? CheckSpot(GrayFrame first, GrayFrame now, Pt centre, Pt offset)
    {
        const int inside = (Radius - InkWidth) * 7 / 10;
        const int reach = 80;
        var marked = new List<(int X, int Y, byte Value)>();
        for (var y = -inside; y <= inside; y++)
        {
            for (var x = -inside; x <= inside; x++)
            {
                var (px, py) = ((int)centre.X + x, (int)centre.Y + y);
                if (px < 0 || py < 0 || px >= first.Width || py >= first.Height)
                {
                    return null;
                }

                marked.Add((px, py, first.Pixels[(py * first.Width) + px]));
            }
        }

        var background = marked.GroupBy(m => m.Value).MaxBy(g => g.Count())!.Key;
        marked.RemoveAll(m => Math.Abs(m.Value - background) < 30);
        var (minX, maxX) = ((int)offset.X + (int)centre.X - inside, (int)offset.X + (int)centre.X + inside);
        var (minY, maxY) = ((int)offset.Y + (int)centre.Y - inside, (int)offset.Y + (int)centre.Y + inside);
        if (marked.Count < 40 || minX < 0 || minY < 0 || maxX >= now.Width || maxY >= now.Height)
        {
            return null;
        }

        double Alike(int off) => marked.Count(m =>
        {
            var (x, y) = (m.X + (int)offset.X, m.Y + (int)offset.Y + off);
            return y >= 0 && y < now.Height && Math.Abs(now.Pixels[(y * now.Width) + x] - m.Value) <= 25;
        }) / (double)marked.Count;

        var best = Enumerable.Range(-reach, (reach * 2) + 1).OrderBy(Math.Abs).MaxBy(Alike);
        return new(offset, Alike(best) >= 0.7 ? best : null, Alike(best));
    }

    /// <summary>
    /// Waits until the pointer rests for two seconds on another window than the one this was started from, so that
    /// the person has all the time they need to switch.
    /// </summary>
    private static (HWND Window, Point Pointer) WaitForPointerToRest()
    {
        Console.WriteLine("Now switch to your page and rest the pointer on a word. The circle appears after 2 seconds of rest.");
        var startedFrom = PInvoke.GetAncestor(PInvoke.GetForegroundWindow(), GET_ANCESTOR_FLAGS.GA_ROOT);
        var (waiting, resting) = (Stopwatch.StartNew(), Stopwatch.StartNew());
        var last = default(Point);
        while (waiting.Elapsed < TimeSpan.FromMinutes(1))
        {
            Thread.Sleep(50);
            PInvoke.GetCursorPos(out Point pointer);
            var window = PInvoke.GetAncestor(PInvoke.WindowFromPoint(pointer), GET_ANCESTOR_FLAGS.GA_ROOT);
            if (window == startedFrom || window != PInvoke.GetForegroundWindow() || Math.Abs(pointer.X - last.X) + Math.Abs(pointer.Y - last.Y) > 2)
            {
                (last, resting) = (pointer, Stopwatch.StartNew());
            }
            else if (resting.Elapsed > TimeSpan.FromSeconds(2))
            {
                return (window, pointer);
            }
        }

        return default;
    }

    private static unsafe string ProgramOf(HWND window)
    {
        uint id;
        _ = PInvoke.GetWindowThreadProcessId(window, &id);
        using var program = Process.GetProcessById((int)id);
        return program.ProcessName;
    }

    private static unsafe RectD WindowBounds(HWND window)
    {
        RECT r;
        PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)).ThrowOnFailure();
        return new(r.left, r.top, r.right - r.left, r.bottom - r.top);
    }

    private static double Middle(List<double> values) => values.Order().ElementAt(values.Count / 2);
}
