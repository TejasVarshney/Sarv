using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Sarv.Windows.Tests;

public class ScreenCaptureTests
{
    private static MonitorInfo Left => new("L", new RectD(-2560, 100, 2560, 1440), 1.5, false);

    [Fact]
    public void Capture_reopens_once_after_access_is_lost()
    {
        var opened = 0;
        using var capture = new ScreenCapture(m => new FakeSource(++opened == 1 ? FrameStatus.AccessLost : FrameStatus.Ok, m));
        Assert.NotNull(capture.Capture(Left));
        Assert.Equal(2, opened);
    }

    [Fact]
    public void No_change_returns_the_previous_frame()
    {
        using var capture = new ScreenCapture(m => new FakeSource([FrameStatus.Ok, FrameStatus.NoChange], m));
        Assert.Same(capture.Capture(Left), capture.Capture(Left));
    }

    [Fact]
    public void A_screen_that_stays_away_is_reported_and_the_next_capture_works()
    {
        var opened = 0;
        using var capture = new ScreenCapture(m => new FakeSource(++opened <= 2 ? FrameStatus.AccessLost : FrameStatus.Ok, m));
        Assert.Throws<ScreenUnavailableException>(() => capture.Capture(Left));
        Assert.NotNull(capture.Capture(Left));
    }

    [Fact]
    public void A_screen_that_cannot_be_opened_is_reported_and_the_next_capture_works()
    {
        var opened = 0;
        using var capture = new ScreenCapture(m => ++opened <= 2 ? throw new InvalidOperationException("asleep") : new FakeSource(FrameStatus.Ok, m));
        Assert.Throws<ScreenUnavailableException>(() => capture.Capture(Left));
        Assert.NotNull(capture.Capture(Left));
    }

    [Fact]
    public void Another_monitor_opens_its_own_source_and_closes_the_old_one()
    {
        var sources = new List<FakeSource>();
        using var capture = new ScreenCapture(m =>
        {
            sources.Add(new FakeSource(FrameStatus.Ok, m));
            return sources[^1];
        });
        capture.Capture(Left);
        var right = Left with { DeviceName = "R" };
        Assert.Equal(right, capture.Capture(right).Monitor);
        Assert.True(sources[0].Disposed);
    }

    [Fact]
    public void Drawings_are_hidden_only_while_capturing()
    {
        var drawings = new FakeDrawings();
        using var capture = new ScreenCapture(m => new FakeSource(FrameStatus.Ok, m)
        {
            OnNext = () => drawings.Log.Add("capture"),
            ComposedAt = _ => Stopwatch.GetElapsedTime(0) + TimeSpan.FromMilliseconds(100),
        });
        capture.CaptureWithout(drawings, Left);
        Assert.Equal(["hidden", "capture", "shown"], drawings.Log);
    }

    [Fact]
    public void A_picture_from_before_the_drawings_were_hidden_is_not_used()
    {
        var old = Stopwatch.GetElapsedTime(0) - TimeSpan.FromSeconds(1);
        using var capture = new ScreenCapture(m => new FakeSource(FrameStatus.Ok, m) { ComposedAt = n => n <= 2 ? old : Stopwatch.GetElapsedTime(0) });
        Assert.True(capture.CaptureWithout(new FakeDrawings(), Left).ComposedAt > old);
    }

    [Fact]
    public void A_picture_already_being_put_together_when_the_drawings_were_hidden_is_not_used()
    {
        var asked = 0;
        using var capture = new ScreenCapture(m => new FakeSource(FrameStatus.Ok, m)
        {
            ComposedAt = n => Stopwatch.GetElapsedTime(0) + TimeSpan.FromMilliseconds((asked = n) == 1 ? 1 : 100),
        });
        capture.CaptureWithout(new FakeDrawings(), Left);
        Assert.Equal(2, asked);
    }

    /// <summary>A slow second screen beside a fast one, and a screen so slow that two refreshes take 67 ms.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(30)]
    public void The_wait_follows_the_refresh_rate_of_the_screen_itself(int refreshRate)
    {
        // A picture every half refresh. The drawings can still be in those dated within one refresh of hiding them.
        var refresh = TimeSpan.FromSeconds(1.0 / refreshRate);
        var drawings = new FakeDrawings();
        using var capture = new ScreenCapture(
            m => new FakeSource(FrameStatus.Ok, m) { ComposedAt = n => drawings.HiddenAt + (refresh * n / 2) }, _ => refresh);
        Assert.True(capture.CaptureWithout(drawings, Left).ComposedAt > drawings.HiddenAt + refresh);
    }

    /// <summary>Hiding what nobody sees changes nothing, so no new picture comes until the screen is opened again.</summary>
    [Fact]
    public void A_still_screen_is_opened_again_for_a_new_picture()
    {
        var (opened, drawings) = (0, new FakeDrawings());
        using var capture = new ScreenCapture(m =>
        {
            opened++;
            drawings.Log.Add("open");
            return new FakeSource([FrameStatus.Ok, FrameStatus.NoChange], m)
            {
                ComposedAt = _ => Stopwatch.GetElapsedTime(0) + TimeSpan.FromMilliseconds(opened == 1 ? -1000 : 30),
            };
        });
        capture.Capture(Left);
        Assert.True(capture.CaptureWithout(drawings, Left).ComposedAt > drawings.HiddenAt);
        Assert.Equal(["open", "hidden", "open", "shown"], drawings.Log);
        Assert.Equal(1, capture.Reopened);
    }

    /// <summary>Seen on 2026-12-31: Windows took longer than the wait, and the picture from before the hiding was returned.</summary>
    [Fact]
    public void A_picture_that_may_show_the_drawings_is_never_returned()
    {
        var drawings = new FakeDrawings();
        using var capture = new ScreenCapture(m => new FakeSource([FrameStatus.Ok, FrameStatus.NoChange], m) { ComposedAt = _ => drawings.HiddenAt });
        capture.Capture(Left);
        Assert.Throws<ScreenUnavailableException>(() => capture.CaptureWithout(drawings, Left));
        Assert.Equal("shown", drawings.Log[^1]);
    }

    /// <summary>Hiding is a call to Windows, which can take its time. Pictures from during the call still show the drawings.</summary>
    [Fact]
    public void Time_counts_from_when_the_drawings_are_hidden_not_from_when_that_was_asked()
    {
        var drawings = new FakeDrawings { Takes = TimeSpan.FromMilliseconds(80) };
        var asked = 0;
        using var capture = new ScreenCapture(
            m => new FakeSource(FrameStatus.Ok, m) { ComposedAt = n => drawings.HiddenAt + TimeSpan.FromMilliseconds((asked = n) == 1 ? -20 : 40) },
            _ => TimeSpan.FromMilliseconds(16));
        Assert.True(capture.CaptureWithout(drawings, Left).ComposedAt > drawings.HiddenAt);
        Assert.Equal(2, asked);
    }

    [Fact]
    public void Drawings_come_back_when_the_capture_fails()
    {
        var drawings = new FakeDrawings();
        using var capture = new ScreenCapture(m => new FakeSource(FrameStatus.AccessLost, m));
        Assert.Throws<ScreenUnavailableException>(() => capture.CaptureWithout(drawings, Left));
        Assert.Equal("shown", drawings.Log[^1]);
    }

    [Fact]
    public async Task A_frame_becomes_a_png_of_the_asked_size_with_the_same_colours()
    {
        // Left half blue, right half red, with four unused bytes at the end of each row.
        const int width = 40, height = 20, stride = (width * 4) + 4;
        var pixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[(y * stride) + (x * 4) + (x < width / 2 ? 0 : 2)] = 255;
            }
        }

        var png = new CapturedFrame(pixels, width, height, stride, Left).ToPng(20, 10);

        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(global::System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(png));
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        Assert.Equal((20u, 10u), (decoder.PixelWidth, decoder.PixelHeight));
        var decoded = (await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)).DetachPixelData();
        Assert.Equal(new byte[] { 255, 0, 0 }, decoded[((5 * 20 * 4) + (3 * 4))..][..3]);
        Assert.Equal(new byte[] { 0, 0, 255 }, decoded[((5 * 20 * 4) + (16 * 4))..][..3]);
    }

    [Fact]
    public void Part_of_a_frame_becomes_a_grey_picture_for_following()
    {
        // 3x2 pixels: black, white, black / blue, green, red.
        byte[] pixels = [0, 0, 0, 0, 255, 255, 255, 0, 0, 0, 0, 0, 255, 0, 0, 0, 0, 255, 0, 0, 0, 0, 255, 0];
        var grey = new CapturedFrame(pixels, 3, 2, 12, Left).ToGray(1, 0, 2, 2);
        Assert.Equal((2, 2), (grey.Width, grey.Height));
        Assert.Equal((255, 0), (grey.Pixels[0], grey.Pixels[1]));
        Assert.True(grey.Pixels[2] > grey.Pixels[3], "green is brighter than red");
    }

    private sealed class FakeSource(FrameStatus[] statuses, MonitorInfo monitor) : IFrameSource
    {
        private int _next;

        public FakeSource(FrameStatus status, MonitorInfo monitor)
            : this([status], monitor)
        {
        }

        public bool Disposed { get; private set; }

        public Action? OnNext { get; init; }

        /// <summary>When the first, second, ... frame was put together by Windows.</summary>
        public Func<int, TimeSpan> ComposedAt { get; init; } = _ => Stopwatch.GetElapsedTime(0);

        public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
        {
            OnNext?.Invoke();
            var status = statuses[Math.Min(_next++, statuses.Length - 1)];
            frame = status == FrameStatus.Ok ? new CapturedFrame(new byte[4], 1, 1, 4, monitor) { ComposedAt = ComposedAt(_next) } : null;
            return status;
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class FakeDrawings : ICaptureExcludable
    {
        public List<string> Log { get; } = [];

        public TimeSpan HiddenAt { get; private set; }

        public TimeSpan Takes { get; init; }

        public void SetExcludedFromCapture(bool excluded)
        {
            Thread.Sleep(Takes);
            Log.Add(excluded ? "hidden" : "shown");
            HiddenAt = excluded ? Stopwatch.GetElapsedTime(0) : HiddenAt;
        }
    }
}
