using System.Diagnostics;
using System.Drawing;
using System.Numerics;
using Sarv.Core.Geometry;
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

    public static int SelfTest()
    {
        var report = new Report();
        using var page = new TestWindow.Remote(TestPicture.Page);
        Thread.Sleep(600);
        var bounds = WindowBounds((HWND)page.Handle);
        var moments = Follow(bounds, new Pt(bounds.X + 420, bounds.Y + 500), TimeSpan.FromSeconds(19), out _);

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
        for (var left = 5; left > 0; left--)
        {
            Console.WriteLine($"Put the pointer on a spot to mark; the circle appears in {left} s");
            Thread.Sleep(1000);
        }

        PInvoke.GetCursorPos(out Point pointer);
        var window = PInvoke.GetAncestor(PInvoke.WindowFromPoint(pointer), GET_ANCESTOR_FLAGS.GA_ROOT);
        var moments = Follow(WindowBounds(window), new Pt(pointer.X, pointer.Y), duration, out var checks);

        // A stop is a new place that then stayed put for a while.
        var settled = moments.Where((m, i) => i + 1 == moments.Count || moments[i + 1].Drawn - m.Drawn > StillFor).ToList();
        var following = settled.Where(m => m.State != FollowState.Lost).ToList();
        Console.WriteLine();
        Report.Info("stops", $"{settled.Count}: {settled.Count(m => m.State == FollowState.Following)} on the spot, "
            + $"{settled.Count(m => m.State == FollowState.OffScreen)} scrolled out of sight, {settled.Count(m => m.State == FollowState.Lost)} lost");
        Report.Info("spot check", $"the picture inside the circle matched the start at {checks.Same} of {checks.Same + checks.Different} stops");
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

    private static List<Moment> Follow(RectD window, Pt spot, TimeSpan duration, out (int Same, int Different) checks)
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
        var (same, different) = (0, 0);
        var checkedMoment = -1;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < duration)
        {
            var now = Stopwatch.GetElapsedTime(0);
            if (moments.Count - 1 > checkedMoment && moments[^1].State == FollowState.Following && now - moments[^1].Drawn > StillFor
                && source.TryNext(TimeSpan.Zero, out var settledFrame) == FrameStatus.Ok)
            {
                checkedMoment = moments.Count - 1;
                (same, different) = SameInside(first, Region(settledFrame!), centre, moments[^1].Offset) ? (same + 1, different) : (same, different + 1);
                continue;
            }

            if (source.TryNext(TimeSpan.FromMilliseconds(100), out var frame) != FrameStatus.Ok)
            {
                continue;
            }

            places.RemoveAll(p => p.Until < frame!.ComposedAt);
            var region = Region(frame!);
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

        checks = (same, different);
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

    /// <summary>Compares only the inside of the circle, as a check that does not depend on the estimator.</summary>
    private static bool SameInside(GrayFrame first, GrayFrame now, Pt centre, Pt offset)
    {
        const int inside = (Radius - InkWidth) * 7 / 10;
        int agree = 0, all = 0;
        for (var y = -inside; y <= inside; y++)
        {
            for (var x = -inside; x <= inside; x++)
            {
                var (ax, ay) = ((int)centre.X + x, (int)centre.Y + y);
                var (bx, by) = (ax + (int)offset.X, ay + (int)offset.Y);
                if (ax < 0 || ay < 0 || bx < 0 || by < 0 || ax >= first.Width || bx >= first.Width || ay >= first.Height || by >= first.Height)
                {
                    continue;
                }

                all++;
                agree += Math.Abs(first.Pixels[(ay * first.Width) + ax] - now.Pixels[(by * now.Width) + bx]) <= 10 ? 1 : 0;
            }
        }

        return all == 0 || agree >= all * 0.95;
    }

    private static unsafe RectD WindowBounds(HWND window)
    {
        RECT r;
        PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)).ThrowOnFailure();
        return new(r.left, r.top, r.right - r.left, r.bottom - r.top);
    }

    private static double Middle(List<double> values) => values.Order().ElementAt(values.Count / 2);
}
