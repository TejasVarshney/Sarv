using System.Diagnostics;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Overlay;
using Sarv.Windows;
using Sarv.Windows.Seeing;
using Vortice.Direct2D1;

namespace Sarv.Proof;

/// <summary>
/// The stricter form of <see cref="CaptureProof"/>. A picture without the drawing proves something only if the drawing could
/// be seen just before and just after it, and was not under another window.
/// </summary>
internal static class SureCaptureProof
{
    private const int Pictures = 250;
    private const int Radius = 200;

    public static int Run()
    {
        var report = new Report();
        foreach (var page in new[] { TestPicture.Grey, TestPicture.Changing })
        {
            using var below = new TestWindow.Remote(page);
            Thread.Sleep(700);
            Measure(report, page == TestPicture.Grey ? "still" : "moving");
        }

        return report.ExitCode;
    }

    private static void Measure(Report report, string over)
    {
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var middle = new Pt(monitor.Bounds.X + (monitor.Bounds.Width / 2), monitor.Bounds.Y + (monitor.Bounds.Height / 2));
        using var overlay = new OverlayWindow(monitor);
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        using var windows = new WindowTracker();
        overlay.Show();
        overlay.Render(context =>
        {
            using var brush = context.CreateSolidColorBrush(new Vortice.Mathematics.Color4(1, 0, 1, 1));
            context.FillEllipse(new Ellipse(new Vector2((float)monitor.Bounds.Width / 2, (float)monitor.Bounds.Height / 2), Radius, Radius), brush);
        });
        Thread.Sleep(300);

        var (counted, clean, reopenedClean) = (0, 0, 0);
        var times = new List<double>();
        var seenBefore = HasInk(capture.Capture(monitor));
        for (var i = 0; i < Pictures; i++)
        {
            var (clock, reopened) = (Stopwatch.StartNew(), capture.Reopened);
            var without = capture.CaptureWithout(overlay, monitor);
            times.Add(clock.Elapsed.TotalMilliseconds);
            var shownAgain = Stopwatch.StartNew();
            Thread.Sleep(50);
            var seenAfter = HasInk(capture.Capture(monitor));
            if (seenBefore && seenAfter)
            {
                counted++;
                clean += HasInk(without) ? 0 : 1;
                reopenedClean += capture.Reopened > reopened && !HasInk(without) ? 1 : 0;
            }

            if (!seenAfter || HasInk(without))
            {
                while (!seenAfter && shownAgain.ElapsedMilliseconds < 600)
                {
                    Thread.Sleep(5);
                    seenAfter = HasInk(capture.Capture(monitor));
                }

                var top = windows.WindowAt(middle);
                Report.Info($"picture {i + 1}", $"ink in it: {HasInk(without)}, opened again: {capture.Reopened > reopened}, the drawing was back "
                    + $"{(seenAfter ? $"after {shownAgain.ElapsedMilliseconds} ms" : "never")}; on top there: "
                    + $"{(windows.All().FirstOrDefault(w => w.Id == top) is { } window ? PictureProof.Describe(window, 0) : "nothing")}");
            }

            seenBefore = seenAfter;
        }

        times.Sort();
        report.Check($"counted ({over})", counted >= Pictures * 0.9, $"the drawing could be seen before and after {counted} of {Pictures} pictures");
        report.Check($"clean ({over})", clean == counted, $"{clean} of these {counted} had no ink; {reopenedClean} of them after opening the screen again");
        Report.Info($"time ({over})", $"longest {times[^1]:F0} ms, median {times[Pictures / 2]:F0} ms");
    }

    private static bool HasInk(CapturedFrame frame)
    {
        for (var y = (frame.Height / 2) - Radius; y < (frame.Height / 2) + Radius; y++)
        {
            for (var x = (frame.Width / 2) - Radius; x < (frame.Width / 2) + Radius; x++)
            {
                var i = (y * frame.Stride) + (x * 4);
                if (ScreenPixels.IsInk((frame.Bgra[i + 2], frame.Bgra[i + 1], frame.Bgra[i])))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
