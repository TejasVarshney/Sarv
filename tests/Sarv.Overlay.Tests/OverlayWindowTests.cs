using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Fakes;
using Sarv.Tests;
using Sarv.Windows;
using SharpGen.Runtime;
using Vortice.Direct2D1;

namespace Sarv.Overlay.Tests;

/// <summary>Real windows that are never shown, so nothing appears on the screen.</summary>
[Collection(ScreenCollection.Name)]
public sealed class OverlayWindowTests
{
    private const int DeviceRemoved = unchecked((int)0x887A0005);
    private static readonly MonitorInfo Somewhere = new(@"\\.\DISPLAY1", new(0, 0, 800, 600), 1, true);

    private readonly List<StandInSurface> _surfaces = [];

    [Fact]
    public void A_reset_while_drawing_is_made_good_at_once()
    {
        using var overlay = Overlay();
        overlay.Render(_ => { });
        _surfaces[0].IsLost = true;
        overlay.Render(_ => { });
        Assert.Equal([1, 1], _surfaces.Select(s => s.Drawn));
        Assert.True(_surfaces[0].IsDisposed);
    }

    /// <summary>A card that was reset does not always say so in the same words.</summary>
    [Fact]
    public void After_any_failure_the_next_drawing_gets_a_new_surface()
    {
        using var overlay = Overlay();
        overlay.Render(_ => { });
        Assert.Throws<InvalidOperationException>(() => overlay.Render(_ => throw new InvalidOperationException("Something else.")));
        overlay.Render(_ => { });
        Assert.Equal(2, _surfaces.Count);
        Assert.True(_surfaces[0].IsDisposed);
    }

    /// <summary>Nothing is painted at rest, so nobody would notice that the drawings are gone.</summary>
    [Fact]
    public async Task Still_drawings_are_drawn_again_after_a_reset()
    {
        var (time, windows, answer) = (new ManualTime(), new FakeWindowTracker(), Guid.NewGuid());
        using var stage = new DrawingStage(
            windows, _ => throw new InvalidOperationException("No pictures here."), new FakeSettings(), time, () => [Somewhere], _ => new BareCanvas(Overlay()));
        stage.Begin(answer, FakeScreenReader.PictureOf(Somewhere));
        var drawing = stage.DrawAsync(answer, new Circle(new(300, 300), 50, 50, null, null), TestContext.Current.CancellationToken);
        Assert.True(Soon(time, () => drawing.IsCompleted));
        await drawing;
        var (drawn, clock) = (-1, new Stopwatch());
        Assert.True(Soon(time, () =>
        {
            if (drawn != _surfaces[0].Drawn)
            {
                drawn = _surfaces[0].Drawn;
                clock.Restart();
            }

            return clock.ElapsedMilliseconds > 100;
        }));

        _surfaces[0].Lose();
        Assert.True(Soon(time, () => _surfaces is [_, { Drawn: > 0 }]));
    }

    [Fact]
    public void An_unplugged_monitor_is_told_and_so_is_its_return()
    {
        IReadOnlyList<MonitorInfo> monitors = [Somewhere];
        using var overlay = new OverlayWindow(Somewhere, () => monitors, Surface);
        var told = 0;
        overlay.MonitorChanged += () => told++;
        monitors = [];
        overlay.FollowMonitor();
        Assert.Equal((1, Somewhere), (told, overlay.Monitor));
        var larger = Somewhere with { Bounds = new(0, 0, 1000, 700) };
        monitors = [larger];
        overlay.FollowMonitor();
        Assert.Equal((2, larger), (told, overlay.Monitor));
    }

    /// <summary>With the real surface: Direct2D also complains when a drawing is broken off half way.</summary>
    [Fact]
    public void The_first_drawing_error_is_the_one_reported()
    {
        using var overlay = new OverlayWindow(Monitors.AtPointer());
        var error = Assert.Throws<InvalidOperationException>(() => overlay.Render(context =>
        {
            context.PushAxisAlignedClip(new Vortice.RawRectF(0, 0, 10, 10), AntialiasMode.Aliased);
            throw new InvalidOperationException("The first thing that went wrong.");
        }));
        Assert.Equal("The first thing that went wrong.", error.Message);

        var painted = false;
        overlay.Render(_ => painted = true);
        Assert.True(painted);
    }

    private OverlayWindow Overlay() => new(Somewhere, () => [Somewhere], Surface);

    private StandInSurface Surface(nint window, MonitorInfo monitor)
    {
        _surfaces.Add(new());
        return _surfaces[^1];
    }

    private static bool Soon(ManualTime time, Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(5); Thread.Sleep(2))
        {
            time.Advance(TimeSpan.FromMilliseconds(50));
            if (done())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A graphics card that can be reset.</summary>
    private sealed class StandInSurface : IOverlaySurface
    {
        public event Action? Lost;

        public int Drawn { get; private set; }

        public bool IsLost { get; set; }

        public bool IsDisposed { get; private set; }

        public void Draw(Action<ID2D1DeviceContext> draw)
        {
            if (IsLost)
            {
                throw new SharpGenException(new Result(DeviceRemoved));
            }

            draw(null!);
            Drawn++;
        }

        public void Lose()
        {
            IsLost = true;
            Lost?.Invoke();
        }

        public void Dispose() => IsDisposed = true;
    }

    /// <summary>Paints nothing, but asks the window for it as the real one does.</summary>
    private sealed class BareCanvas(OverlayWindow overlay) : IStageCanvas
    {
        public event Action? MonitorChanged
        {
            add => overlay.MonitorChanged += value;
            remove => overlay.MonitorChanged -= value;
        }

        public void Render(IReadOnlyList<InkedItem> items) => overlay.Render(_ => { });

        public void Forget(IReadOnlyList<Guid> gone)
        {
        }

        public void Show()
        {
        }

        public void Hide()
        {
        }

        public void SetExcludedFromCapture(bool excluded)
        {
        }

        public void Dispose() => overlay.Dispose();
    }
}
