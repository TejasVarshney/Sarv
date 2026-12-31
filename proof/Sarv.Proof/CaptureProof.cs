using System.Diagnostics;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Overlay;
using Sarv.Windows;
using Vortice.Direct2D1;

namespace Sarv.Proof;

/// <summary>Proves that the screen can be read without the drawings, while people and screen sharing still see them.</summary>
internal static class CaptureProof
{
    private const int Captures = 100;
    private const int WatchedCaptures = 20;
    private const int Radius = 200;

    public static int Run()
    {
        var report = new Report();
        foreach (var picture in new[] { TestPicture.Grey, TestPicture.Changing })
        {
            using var below = new TestWindow.Remote(picture);
            Thread.Sleep(700);
            Measure(report, picture == TestPicture.Grey ? "still" : "moving");
        }

        return report.ExitCode;
    }

    /// <summary>The same captures at a pace a person can judge.</summary>
    public static int Watch()
    {
        for (var left = 5; left > 0; left--)
        {
            Console.WriteLine($"The shape appears in {left} s");
            Thread.Sleep(1000);
        }

        var monitor = Monitors.AtPointer();
        using var overlay = new OverlayWindow(monitor);
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        ShowShape(overlay);
        Thread.Sleep(2000);
        for (var i = 0; i < WatchedCaptures; i++)
        {
            capture.CaptureWithout(overlay, monitor);
            Thread.Sleep(500);
        }

        Thread.Sleep(1000);
        Console.WriteLine("Finished");
        return 0;
    }

    private static void Measure(Report report, string over)
    {
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var overlay = new OverlayWindow(monitor);
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        ShowShape(overlay);
        Thread.Sleep(300);

        var clock = Stopwatch.StartNew();
        var first = capture.Capture(monitor);
        Report.Info($"open ({over})", $"{clock.Elapsed.TotalMilliseconds:F0} ms to open the screen and take the first picture, {first.Width}x{first.Height}");

        int visible = CountInk(first) > 0 ? 1 : 0, excluded = 0, restored = 0, most = 0;
        var times = new List<double>();
        for (var i = 0; i < Captures; i++)
        {
            clock.Restart();
            var without = capture.CaptureWithout(overlay, monitor);
            times.Add(clock.Elapsed.TotalMilliseconds);
            most = Math.Max(most, CountInk(without));
            excluded += CountInk(without) == 0 ? 1 : 0;

            Thread.Sleep(50);
            restored += CountInk(capture.Capture(monitor)) > 0 ? 1 : 0;
        }

        times.Sort();
        report.Check($"visible ({over})", visible == 1, $"a normal capture has {CountInk(first)} ink pixels");
        report.Check($"excluded ({over})", excluded == Captures, $"{excluded} of {Captures} captures had no ink at all; the most found was {most} pixels");
        report.Check($"restored ({over})", restored == Captures, $"ink was back in {restored} of {Captures} normal captures 50 ms later");
        report.Check($"time ({over})", times[^1] <= 80, $"longest {times[^1]:F0} ms, median {times[Captures / 2]:F0} ms");
    }

    private static void ShowShape(OverlayWindow overlay)
    {
        overlay.Show();
        overlay.Render(context =>
        {
            using var brush = context.CreateSolidColorBrush(new Vortice.Mathematics.Color4(1, 0, 1, 1));
            var bounds = overlay.Monitor.Bounds;
            context.FillEllipse(new Ellipse(new Vector2((float)bounds.Width / 2, (float)bounds.Height / 2), Radius, Radius), brush);
        });
    }

    /// <summary>Looks only where the shape is, since the taskbar can have pink pixels of its own.</summary>
    private static int CountInk(CapturedFrame frame)
    {
        var count = 0;
        for (var y = (frame.Height / 2) - Radius; y < (frame.Height / 2) + Radius; y++)
        {
            for (var x = (frame.Width / 2) - Radius; x < (frame.Width / 2) + Radius; x++)
            {
                var i = (y * frame.Stride) + (x * 4);
                count += ScreenPixels.IsInk((frame.Bgra[i + 2], frame.Bgra[i + 1], frame.Bgra[i])) ? 1 : 0;
            }
        }

        return count;
    }
}
