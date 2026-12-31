using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Fakes;
using Sarv.Windows.Seeing;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Sarv.Windows.Tests;

/// <summary>Against stand-ins for the screen, the drawings and other programs. The real ones are in the picture proof.</summary>
public sealed class ScreenReaderTests : IDisposable
{
    private const byte Page = 200;
    private const byte Ink = 77;

    private static readonly MonitorInfo Main = new("M", new RectD(0, 0, 400, 300), 1, true);

    private readonly ManualTime _time = new();
    private readonly FakeWindowTracker _windows = new();
    private readonly FakePasswords _passwords = new();
    private readonly FakeDrawings _drawings = new();
    private readonly List<FakeScreen> _screens = [];
    private ScreenReader? _reader;

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    public void Dispose() => _reader?.Dispose();

    /// <summary>At 100% and 150% scaling, and on a monitor left of and above the main one. Places are always in real pixels.</summary>
    [Theory]
    [InlineData(1.0, 0, 0)]
    [InlineData(1.5, 0, 0)]
    [InlineData(1.0, -3136, -200)]
    [InlineData(1.5, -3136, -200)]
    public async Task A_password_field_is_black_in_both_pictures(double scale, double x, double y)
    {
        var monitor = new MonitorInfo("M", new RectD(x, y, 3136, 1000), scale, false);
        _passwords.Now = [new(x + 1000, y + 400, 200, 40)];
        var picture = await Reader(monitor).TakeAsync(Stop);

        var full = await Decode(await picture.FullPng);
        Assert.Equal(0, full.At(1000, 400));
        Assert.Equal(0, full.At(1199, 439));
        Assert.Equal(0, full.At(996, 396));
        Assert.Equal(Page, full.At(995, 396));

        var small = await Decode(picture.Image.Png);
        Assert.Equal(1568, small.Width);
        Assert.Equal(0, small.At(500, 200));
        Assert.Equal(0, small.At(599, 219));
        Assert.Equal(Page, small.At(490, 200));

        // For following the page, the picture must be what is really there. It never leaves the memory.
        Assert.Equal(Page, picture.Grey.Pixels[(420 * 3136) + 1100]);
    }

    [Fact]
    public async Task A_slow_search_does_not_hold_up_the_picture()
    {
        _passwords.Now = [new(10, 10, 50, 20)];
        _passwords.NeverEnds = true;
        var reader = Reader(Main, TimeProvider.System);
        await reader.TakeAsync(Stop);
        var clock = Stopwatch.StartNew();
        var picture = await reader.TakeAsync(Stop);
        Assert.True(clock.ElapsedMilliseconds < 400, $"{clock.ElapsedMilliseconds} ms");

        // What it had found by then is black all the same.
        Assert.Equal(0, (await Decode(await picture.FullPng)).At(20, 15));
    }

    [Fact]
    public async Task What_was_found_when_the_key_went_down_counts_when_the_search_does_not_finish()
    {
        _passwords.Now = [new(10, 10, 50, 20)];
        var reader = Reader(Main, TimeProvider.System);
        reader.Prepare();
        Assert.True(SpinWait.SpinUntil(() => _passwords.Searches == 1, 2000));
        _passwords.Now = [];
        _passwords.NeverEnds = true;
        Assert.Equal(0, (await Decode(await (await reader.TakeAsync(Stop)).FullPng)).At(20, 15));
    }

    [Fact]
    public async Task A_field_that_is_gone_since_the_key_went_down_is_not_black()
    {
        _passwords.Now = [new(10, 10, 50, 20)];
        var reader = Reader(Main);
        reader.Prepare();
        Assert.True(SpinWait.SpinUntil(() => _passwords.Searches == 1, 2000));
        _passwords.Now = [];
        Assert.Equal(Page, (await Decode(await (await reader.TakeAsync(Stop)).FullPng)).At(20, 15));
    }

    [Fact]
    public async Task It_closes_after_10_s()
    {
        var reader = Reader(Main);
        reader.Prepare();
        Assert.True(SpinWait.SpinUntil(() => _screens.Count == 1, 2000));
        _time.Advance(TimeSpan.FromSeconds(9));
        await reader.TakeAsync(Stop);
        _time.Advance(TimeSpan.FromSeconds(9));
        Assert.False(_screens[0].IsClosed);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(SpinWait.SpinUntil(() => _screens[0].IsClosed, 2000));
        await reader.TakeAsync(Stop);
        Assert.Equal(2, _screens.Count);
    }

    [Fact]
    public async Task Preparing_opens_the_screen_once()
    {
        var reader = Reader(Main);
        for (var i = 0; i < 5; i++)
        {
            reader.Prepare();
        }

        await reader.TakeAsync(Stop);
        Assert.Single(_screens);
    }

    [Fact]
    public async Task A_picture_that_may_show_drawings_is_never_returned()
    {
        _drawings.AreShown = true;
        var reader = Reader(Main, stalled: _ => true);
        await Assert.ThrowsAsync<ScreenUnavailableException>(() => reader.TakeAsync(Stop));
        Assert.False(_drawings.IsHidden);
    }

    [Fact]
    public async Task A_still_screen_with_no_visible_ink_still_gives_a_picture()
    {
        _drawings.AreShown = true;
        _drawings.AreOutOfSight = true;
        var reader = Reader(Main);
        reader.Prepare();
        Assert.Equal(Page, (await reader.TakeAsync(Stop)).Grey.Pixels[0]);
    }

    /// <summary>Seen on 2026-12-31: Windows took 62 ms, longer than the wait, and the picture still showed ink.</summary>
    [Fact]
    public async Task A_screen_that_stalls_past_the_wait_is_taken_again()
    {
        _drawings.AreShown = true;
        var reader = Reader(Main, stalled: opened => opened == 1);
        reader.Prepare();
        Assert.Equal(Page, (await reader.TakeAsync(Stop)).Grey.Pixels[0]);
        Assert.Equal(2, _screens.Count);
        Assert.False(_drawings.IsHidden);
    }

    [Fact]
    public async Task Without_drawings_nothing_is_hidden_and_a_still_screen_is_not_opened_again()
    {
        var reader = Reader(Main);
        await reader.TakeAsync(Stop);
        await reader.TakeAsync(Stop);
        Assert.Single(_screens);
        Assert.Equal(0, _drawings.TimesHidden);
    }

    [Fact]
    public async Task The_full_picture_does_not_hold_up_TakeAsync()
    {
        // Noise is slow to pack.
        var picture = await Reader(new MonitorInfo("M", new RectD(0, 0, 6000, 4000), 1, true), noise: true).TakeAsync(Stop);
        Assert.False(picture.FullPng.IsCompleted);
        Assert.Equal((6000, 4000), await SizeOf(await picture.FullPng));
    }

    [Theory]
    [InlineData(3000, 2000, 1568, 1045)]
    [InlineData(1000, 2000, 784, 1568)]
    [InlineData(800, 600, 800, 600)]
    public async Task The_small_picture_is_1568_on_its_long_edge(int width, int height, int smallWidth, int smallHeight)
    {
        var picture = await Reader(new MonitorInfo("M", new RectD(0, 0, width, height), 1, true)).TakeAsync(Stop);
        Assert.Equal((smallWidth, smallHeight), await SizeOf(picture.Image.Png));
        Assert.Equal((smallWidth, smallHeight), (picture.Image.Width, picture.Image.Height));
        Assert.Equal((smallWidth, smallHeight), (picture.Map.ImageWidth, picture.Map.ImageHeight));
        Assert.Equal((width, height), (picture.Grey.Width, picture.Grey.Height));
    }

    [Fact]
    public async Task The_window_places_are_those_of_the_picture()
    {
        var then = new WindowPlace(1, new(0, 0, 100, 100), false);
        var later = then with { Bounds = new(50, 0, 100, 100) };
        _windows.Set(then);
        var searched = new TaskCompletionSource<bool>();
        _passwords.Ends = searched.Task;
        var taking = Reader(Main).TakeAsync(Stop);

        // The student moves the window while password fields are still being looked for.
        await _passwords.Awaited.WaitAsync(TimeSpan.FromSeconds(5), Stop);
        _windows.Set(later);
        searched.SetResult(true);
        Assert.Equal([then], (await taking).Windows);
    }

    [Fact]
    public async Task Another_monitor_can_be_asked_for()
    {
        var other = Main with { DeviceName = "O", Bounds = new(400, 0, 200, 100) };
        var picture = await Reader(Main).TakeAsync(other, Stop);
        Assert.Equal(other, picture.Monitor);
        Assert.Equal(200, picture.Grey.Width);
    }

    [Fact]
    public async Task A_screen_that_cannot_be_read_is_said_and_preparing_does_not_mind()
    {
        _reader = new ScreenReader(() => null, _ => throw new InvalidOperationException("locked"), _windows, _time, _passwords, () => throw new InvalidOperationException("no pointer"));
        _reader.Prepare();
        await Assert.ThrowsAsync<ScreenUnavailableException>(() => _reader.TakeAsync(Stop));
        await Assert.ThrowsAsync<ScreenUnavailableException>(() => _reader.TakeAsync(Main, Stop));
    }

    [Fact]
    public async Task Giving_up_is_honoured()
    {
        _passwords.NeverEnds = true;
        using var stop = new CancellationTokenSource();
        var taking = Reader(Main).TakeAsync(stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => taking);
    }

    private static async Task<(int, int)> SizeOf(byte[] png)
    {
        var picture = await Decode(png);
        return (picture.Width, picture.Pixels.Length / 4 / picture.Width);
    }

    private static async Task<Decoded> Decode(byte[] png)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(global::System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(png));
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return new((int)decoder.PixelWidth, pixels.DetachPixelData());
    }

    private ScreenReader Reader(
        MonitorInfo monitor, TimeProvider? time = null, Func<int, bool>? stalled = null, bool noise = false) =>
        _reader = new ScreenReader(
            () => _drawings.AreShown ? _drawings : null,
            m =>
            {
                _screens.Add(new FakeScreen(m, _drawings, stalled?.Invoke(_screens.Count + 1) ?? false, noise));
                return _screens[^1];
            },
            _windows,
            time ?? _time,
            _passwords,
            () => monitor);

    private sealed record Decoded(int Width, byte[] Pixels)
    {
        public byte At(int x, int y) => Pixels[((y * Width) + x) * 4];
    }

    /// <summary>One picture when opened, and another only when something on it changes, like the real one.</summary>
    /// <param name="isStalled">Hiding the drawings never shows.</param>
    private sealed class FakeScreen(MonitorInfo monitor, FakeDrawings drawings, bool isStalled, bool noise) : IFrameSource
    {
        private byte? _shown;

        public bool IsClosed { get; private set; }

        public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
        {
            var now = !isStalled && drawings.IsHidden || !drawings.AreShown || drawings.AreOutOfSight ? Page : Ink;
            if (_shown == now)
            {
                Thread.Sleep(timeout);
                frame = null;
                return FrameStatus.NoChange;
            }

            _shown = now;
            var (width, height) = ((int)monitor.Bounds.Width, (int)monitor.Bounds.Height);
            var pixels = new byte[width * height * 4];
            Array.Fill(pixels, now);
            if (noise)
            {
                new Random(1).NextBytes(pixels);
            }

            var at = Stopwatch.GetElapsedTime(0) + TimeSpan.FromMilliseconds(isStalled ? -1000 : 100);
            frame = new(pixels, width, height, width * 4, monitor) { ComposedAt = at };
            return FrameStatus.Ok;
        }

        public void Dispose() => IsClosed = true;
    }

    private sealed class FakeDrawings : ICaptureExcludable
    {
        public bool AreShown { get; set; }

        public bool AreOutOfSight { get; set; }

        public bool IsHidden { get; private set; }

        public int TimesHidden { get; private set; }

        public void SetExcludedFromCapture(bool excluded)
        {
            IsHidden = excluded;
            TimesHidden += excluded ? 1 : 0;
        }
    }

    private sealed class FakePasswords : IPasswordFields
    {
        private readonly TaskCompletionSource _awaited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _searches;

        /// <summary>Done as soon as someone waits for a search to end.</summary>
        public Task Awaited => _awaited.Task;

        public IReadOnlyList<RectD> Now { get; set; } = [];

        public bool NeverEnds { get; set; }

        public Task<bool> Ends { get; set; } = Task.FromResult(true);

        public int Searches => Volatile.Read(ref _searches);

        public IPasswordSearch Search(MonitorInfo monitor)
        {
            var search = new Found(Now, NeverEnds ? new TaskCompletionSource<bool>().Task : Ends, _awaited);
            Interlocked.Increment(ref _searches);
            return search;
        }

        private sealed class Found(IReadOnlyList<RectD> places, Task<bool> done, TaskCompletionSource awaited) : IPasswordSearch
        {
            public IReadOnlyList<RectD> Places => places;

            public Task<bool> Done
            {
                get
                {
                    awaited.TrySetResult();
                    return done;
                }
            }
        }
    }
}
