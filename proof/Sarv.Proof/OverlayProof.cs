using System.Diagnostics;
using System.Drawing;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Overlay;
using Sarv.Windows;
using Vortice.Direct2D1;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof;

/// <summary>Proves that drawing over other apps is smooth, never takes clicks or focus, and costs nothing when still.</summary>
internal static class OverlayProof
{
    private const int StrokeCount = 40;
    private const int PointsPerStroke = 60;
    private static readonly Vortice.Mathematics.Color4 Magenta = new(1, 0, 1, 1);

    public static int Run()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        Report.Info("monitor", $"{monitor.Bounds.Width}x{monitor.Bounds.Height} at {monitor.Scale:P0}, driven by {MonitorGraphics.AdapterName(monitor.DeviceName)}");

        using var below = new TestWindow.Remote(TestPicture.Changing);
        Thread.Sleep(700);

        using var overlay = new OverlayWindow(monitor);
        PInvoke.SHQueryUserNotificationState(out var stateBefore);
        var before = PInvoke.GetForegroundWindow();
        overlay.Show();
        Thread.Sleep(300);
        var after = PInvoke.GetForegroundWindow();
        report.Check("focus", before == after, $"foreground window {(nint)before:x} before, {(nint)after:x} after (test window is {below.Handle:x})");

        var grid = (from y in new[] { .25, .5, .75 } from x in new[] { .2, .5, .8 }
                    select new Pt(monitor.Bounds.X + (monitor.Bounds.Width * x), monitor.Bounds.Y + (monitor.Bounds.Height * y))).ToArray();
        var inked = new[] { grid[0], grid[4], grid[8] };

        FrameTimes(overlay, inked, report);
        ReportRefreshRate();
        ClickThrough(grid, inked, below, overlay, report);

        below.BringToFront();
        Thread.Sleep(300);
        report.Check("topmost", IsAbove(overlay.Handle, below.Handle), $"foreground is now {(nint)PInvoke.GetForegroundWindow():x}");

        Exclusion(overlay, inked[1], report);
        Idle(report);
        PInvoke.SHQueryUserNotificationState(out var state);
        overlay.Hide();
        Thread.Sleep(1000);
        PInvoke.SHQueryUserNotificationState(out var stateHidden);
        report.Check("not-fullscreen", state == stateBefore, $"Windows reports {stateBefore} before the overlay, {state} with it, {stateHidden} once hidden");
        return report.ExitCode;
    }

    public static int Watch(TimeSpan duration)
    {
        for (var left = 5; left > 0; left--)
        {
            Console.WriteLine($"Drawing starts in {left} s");
            Thread.Sleep(1000);
        }

        using var overlay = new OverlayWindow(Monitors.AtPointer());
        overlay.MonitorChanged += () => Console.WriteLine($"Display changed: {overlay.Monitor}");
        overlay.Show();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < duration)
        {
            overlay.Render(context =>
            {
                var bounds = overlay.Monitor.Bounds;
                DrawStrokes(context, bounds, clock.Elapsed, []);

                // A frame along the very edge shows at once whether the overlay still fits the screen.
                using var brush = context.CreateSolidColorBrush(Magenta);
                context.DrawRectangle(new Vortice.Mathematics.Rect(4, 4, (float)bounds.Width - 8, (float)bounds.Height - 8), brush, 8);
            });
        }

        Console.WriteLine("Finished");
        return 0;
    }

    private static void FrameTimes(OverlayWindow overlay, Pt[] inked, Report report)
    {
        var gaps = new List<double>();
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed;
        while (clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            overlay.Render(context => DrawStrokes(context, overlay.Monitor.Bounds, clock.Elapsed, inked));
            var now = clock.Elapsed;
            gaps.Add((now - last).TotalMilliseconds);
            last = now;
        }

        Report.Info("first frames", string.Join(", ", gaps.Take(5).Select(g => $"{g:F0}")) + " ms; the first includes opening the graphics card");

        // The first gaps include making the surface.
        var sorted = gaps.Skip(5).Order().ToArray();
        double At(double share) => sorted[(int)((sorted.Length - 1) * share)];
        var p95 = At(.95);
        report.Check("frame-time", p95 <= 17.5,
            $"95% within {p95:F1} ms; median {At(.5):F1}, 99% {At(.99):F1}, longest {sorted[^1]:F1} ms; {sorted.Length / 10.0:F0} frames a second");
    }

    private static unsafe void ReportRefreshRate()
    {
        var timing = new DWM_TIMING_INFO { cbSize = (uint)sizeof(DWM_TIMING_INFO) };
        if (PInvoke.DwmGetCompositionTimingInfo(default, &timing).Succeeded)
        {
            Report.Info("refresh rate", $"screen {Rate(timing.rateRefresh):F0} Hz, Windows composes at {Rate(timing.rateCompose):F0} Hz");
        }

        static double Rate(UNSIGNED_RATIO r) => r.uiDenominator == 0 ? 0 : (double)r.uiNumerator / r.uiDenominator;
    }

    private static void ClickThrough(Pt[] grid, Pt[] inked, TestWindow.Remote below, OverlayWindow overlay, Report report)
    {
        Thread.Sleep(100);
        var visible = inked.Count(p => ScreenPixels.IsInk(ScreenPixels.At(p)));
        var hits = grid.Select(p => (nint)PInvoke.GetAncestor(
            PInvoke.WindowFromPoint(new Point((int)p.X, (int)p.Y)), GET_ANCESTOR_FLAGS.GA_ROOT)).ToArray();
        report.Check("click-through", visible == inked.Length && hits.All(h => h == below.Handle) && !hits.Contains(overlay.Handle),
            $"{hits.Count(h => h == below.Handle)} of {hits.Length} points reach the window below, {hits.Count(h => h == overlay.Handle)} stop at the overlay, the rest land on another window that came in front; ink really visible at {visible} of {inked.Length} stroke points");
    }

    private static void Exclusion(OverlayWindow overlay, Pt inkedPoint, Report report)
    {
        overlay.SetExcludedFromCapture(true);
        Thread.Sleep(100);
        var hidden = !ScreenPixels.IsInk(ScreenPixels.At(inkedPoint));
        overlay.SetExcludedFromCapture(false);
        Thread.Sleep(100);
        var back = ScreenPixels.IsInk(ScreenPixels.At(inkedPoint));
        report.Check("excludable", hidden && back, $"left out of captures: {hidden}; back afterwards: {back}");
    }

    private static void Idle(Report report)
    {
        using var self = Process.GetCurrentProcess();
        Thread.Sleep(500);
        self.Refresh();
        var used = self.TotalProcessorTime;
        var clock = Stopwatch.StartNew();
        Thread.Sleep(5000);
        self.Refresh();
        var ofOneCore = (self.TotalProcessorTime - used) / clock.Elapsed * 100;
        report.Check("idle", ofOneCore < 0.5, $"{ofOneCore:F2}% of one processor core, {ofOneCore / Environment.ProcessorCount:F3}% of the whole processor");
    }

    private static bool IsAbove(nint upper, nint lower)
    {
        for (var window = PInvoke.GetTopWindow(default); !window.IsNull; window = PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_HWNDNEXT))
        {
            if (window == (HWND)upper)
            {
                return true;
            }

            if (window == (HWND)lower)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Forty wavy strokes, each being drawn over and over, plus a still blob on each given point.</summary>
    private static void DrawStrokes(ID2D1DeviceContext context, RectD bounds, TimeSpan elapsed, Pt[] blobs)
    {
        using var brush = context.CreateSolidColorBrush(Magenta);
        foreach (var blob in blobs)
        {
            context.FillEllipse(new Ellipse(new Vector2((float)(blob.X - bounds.X), (float)(blob.Y - bounds.Y)), 20, 20), brush);
        }

        for (var s = 0; s < StrokeCount; s++)
        {
            var shown = ((elapsed.TotalSeconds * 0.7) + (s * 0.13)) % 1.5;
            var points = (int)(Math.Min(1, shown) * PointsPerStroke);
            var from = Point(0);
            for (var p = 1; p <= points; p++)
            {
                var to = Point(p);
                context.DrawLine(from, to, brush, 5);
                from = to;
            }

            Vector2 Point(int p)
            {
                var x = bounds.Width * (0.05 + (0.9 * p / PointsPerStroke));
                var y = bounds.Height * (0.05 + (0.9 * s / StrokeCount));
                return new((float)x, (float)(y + (Math.Sin((p * 0.35) + s) * 18)));
            }
        }
    }
}
