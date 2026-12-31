using System.Diagnostics;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Overlay;
using Sarv.Windows;
using Sarv.Windows.Seeing;
using Vortice.Direct2D1;
using Vortice.WIC;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Sarv.Proof;

/// <summary>
/// Proves on a page of our own that the picture for the AI has neither drawings nor passwords in it. Every picture stays in
/// memory and is thrown away.
/// </summary>
internal static class PictureProof
{
    private const int Pictures = 20;
    private const int Radius = 200;

    /// <param name="only">Such as "still", to repeat one part.</param>
    public static async Task<int> Run(string? only)
    {
        var report = new Report();
        using var windows = new WindowTracker();

        // As when a student asks: the key goes down, and 300 ms later the picture is wanted.
        await Measure(report, windows, "still", moving: false, stalls: false, TimeSpan.FromMilliseconds(300), only);
        await Measure(report, windows, "moving", moving: true, stalls: false, TimeSpan.FromMilliseconds(300), only);

        // As when Windows is held up longer than the wait: no new picture comes after hiding the drawings.
        await Measure(report, windows, "stalled, still", moving: false, stalls: true, TimeSpan.FromMilliseconds(120), only);
        await Measure(report, windows, "stalled, moving", moving: true, stalls: true, TimeSpan.FromMilliseconds(120), only);
        return report.ExitCode;
    }

    private static async Task Measure(Report report, WindowTracker windows, string how, bool moving, bool stalls, TimeSpan ahead, string? only)
    {
        if (only is not null && only != how)
        {
            return;
        }

        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var page = new PasswordPage.Remote(moving);
        using var overlay = new OverlayWindow(monitor);
        var drawings = new Drawings(overlay);
        ShowShape(overlay);
        using var plain = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        void CheckSeen(string when)
        {
            // The first drawing takes a moment to appear.
            var until = Stopwatch.StartNew();
            var usual = plain.Capture(monitor);
            while (CountInk(usual) == 0 && until.ElapsedMilliseconds < 3000)
            {
                Thread.Sleep(50);
                usual = plain.Capture(monitor);
            }

            report.Check($"seen ({how})", CountInk(usual) > 0 && !IsBlack(usual, page.Box),
                $"{when}, a normal picture has {CountInk(usual)} ink pixels and {(IsBlack(usual, page.Box) ? "a black box" : "shows the password box")}");
        }

        CheckSeen("before");

        using var reader = new ScreenReader(
            () => drawings,
            m => stalls ? new StallingSource(new GraphicsCaptureFrameSource(m), drawings) : new GraphicsCaptureFrameSource(m),
            windows,
            TimeProvider.System);
        int clean = 0, black = 0, both = 0;
        var times = new List<double>();
        for (var i = 0; i < Pictures; i++)
        {
            reader.Prepare();
            await Task.Delay(ahead);
            var clock = Stopwatch.StartNew();
            var picture = await reader.TakeAsync(monitor, default);
            times.Add(clock.Elapsed.TotalMilliseconds);

            var full = Decode(await picture.FullPng, monitor);
            var small = Decode(picture.Image.Png, monitor);
            var inSmall = InSmall(page.Box, picture);
            var isClean = CountInk(full) == 0 && CountInk(small) == 0;
            var isBlack = IsBlack(full, page.Box) && IsBlack(small, inSmall);
            clean += isClean ? 1 : 0;
            black += isBlack ? 1 : 0;
            both += isClean && isBlack ? 1 : 0;
            if (!isClean || !isBlack)
            {
                Report.Info($"picture {i + 1}", $"after {times[^1]:F0} ms: ink {InkPlace(full)}, box black in full {IsBlack(full, page.Box)}, in small {IsBlack(small, inSmall)}; "
                    + $"windows from the top: {string.Join("; ", picture.Windows.Where(w => !w.Minimised).Take(4).Select(w => Describe(w, page.Handle)))}");
            }
        }

        CheckSeen("after");
        times.Sort();
        report.Check($"clean ({how})", both == Pictures, $"{clean} of {Pictures} without ink, {black} of {Pictures} with a black password box, {both} with both");
        report.Check($"again ({how})", !stalls || reader.Reopened == Pictures, $"the screen was opened again for {reader.Reopened} of {Pictures}");
        if (stalls)
        {
            Report.Info($"time ({how})", $"longest {times[^1]:F0} ms, median {times[Pictures / 2]:F0} ms");
        }
        else
        {
            report.Check($"time ({how})", times[^1] <= 150, $"longest {times[^1]:F0} ms, median {times[Pictures / 2]:F0} ms");
        }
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

    private static RectD InSmall(RectD onScreen, ScreenPicture picture)
    {
        var (from, to) = (picture.Map.ToImage(new(onScreen.X, onScreen.Y)), picture.Map.ToImage(new(onScreen.Right, onScreen.Bottom)));
        return new(from.X, from.Y, to.X - from.X, to.Y - from.Y);
    }

    private static int CountInk(CapturedFrame frame)
    {
        var count = 0;
        for (var i = 0; i < frame.Height * frame.Stride; i += 4)
        {
            count += ScreenPixels.IsInk((frame.Bgra[i + 2], frame.Bgra[i + 1], frame.Bgra[i])) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Only the kind of window and its program: titles can be private.</summary>
    private static unsafe string Describe(WindowPlace window, long page)
    {
        uint process = 0;
        _ = PInvoke.GetWindowThreadProcessId((HWND)(nint)window.Id, &process);
        var name = "gone";
        try
        {
            name = Process.GetProcessById((int)process).ProcessName;
        }
        catch (ArgumentException)
        {
        }

        var b = window.Bounds;
        return $"{(window.Id == page ? "our page" : name)} {b.Width}x{b.Height} at {b.X},{b.Y}";
    }

    private static string InkPlace(CapturedFrame frame)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1, count = 0;
        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                var i = (y * frame.Stride) + (x * 4);
                if (ScreenPixels.IsInk((frame.Bgra[i + 2], frame.Bgra[i + 1], frame.Bgra[i])))
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                    count++;
                }
            }
        }

        return count == 0 ? "none" : $"{count} pixels in {left},{top} to {right},{bottom}";
    }

    private static bool IsBlack(CapturedFrame frame, RectD part)
    {
        for (var y = (int)part.Y; y < (int)part.Bottom; y++)
        {
            for (var x = (int)part.X; x < (int)part.Right; x++)
            {
                var i = (y * frame.Stride) + (x * 4);
                if (frame.Bgra[i] + frame.Bgra[i + 1] + frame.Bgra[i + 2] != 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static unsafe CapturedFrame Decode(byte[] png, MonitorInfo monitor)
    {
        using var factory = new IWICImagingFactory();
        using var stream = new MemoryStream(png);
        using var decoder = factory.CreateDecoderFromStream(stream);
        using var page = decoder.GetFrame(0);
        using var plain = factory.CreateFormatConverter();
        plain.Initialize(page, PixelFormat.Format32bppBGR, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
        var (width, height) = (plain.Size.Width, plain.Size.Height);
        var pixels = new byte[width * height * 4];
        fixed (byte* to = pixels)
        {
            plain.CopyPixels((uint)(width * 4), (uint)pixels.Length, (nint)to);
        }

        return new(pixels, width, height, width * 4, monitor);
    }

    private sealed class Drawings(OverlayWindow overlay) : ICaptureExcludable
    {
        public int TimesHidden { get; private set; }

        public void SetExcludedFromCapture(bool excluded)
        {
            TimesHidden += excluded ? 1 : 0;
            overlay.SetExcludedFromCapture(excluded);
        }
    }

    /// <summary>The real screen, but nothing new comes from it once the drawings were hidden, until it is opened again.</summary>
    private sealed class StallingSource(IFrameSource screen, Drawings drawings) : IFrameSource
    {
        private readonly int _openedAt = drawings.TimesHidden;

        public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
        {
            if (drawings.TimesHidden == _openedAt)
            {
                return screen.TryNext(timeout, out frame);
            }

            Thread.Sleep(timeout);
            frame = null;
            return FrameStatus.NoChange;
        }

        public void Dispose() => screen.Dispose();
    }
}
