using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Tests;
using Sarv.Windows.Seeing;

namespace Sarv.Windows.Tests;

/// <summary>With small windows of our own on the real screen, which other windows can be behind but not above.</summary>
[Collection(ScreenCollection.Name)]
public sealed class WindowTrackerTests : IDisposable
{
    private static readonly RectD Left = new(300, 300, 200, 150);
    private static readonly RectD Right = new(400, 350, 200, 150);

    private readonly TestWindows _windows = new();

    /// <summary>Our own windows do not count, so here none is ours.</summary>
    private readonly WindowTracker _tracker = new(ourProcess: 0);

    public void Dispose()
    {
        _tracker.Dispose();
        _windows.Dispose();
    }

    [Fact]
    public void Every_move_is_noticed_within_50_ms()
    {
        var window = _windows.Open(Left);
        Assert.Equal(Left, _tracker.Where(window)!.Bounds);
        using var changed = new AutoResetEvent(false);
        Thread.Sleep(100);
        _tracker.Changed += () => changed.Set();
        for (var i = 1; i <= 5; i++)
        {
            Thread.Sleep(60);
            changed.Reset();
            var to = Left with { X = Left.X + (i * 20) };
            var clock = Stopwatch.StartNew();
            _windows.Move(window, to);
            Assert.True(changed.WaitOne(1000), "nothing was noticed");
            Assert.True(clock.ElapsedMilliseconds < 50, $"{clock.ElapsedMilliseconds} ms");
            Assert.Equal(to, _tracker.Where(window)!.Bounds);
        }
    }

    [Fact]
    public void The_last_of_many_quick_moves_is_noticed_and_they_come_at_most_every_8_ms()
    {
        var window = _windows.Open(Left);
        Thread.Sleep(100);
        var times = new List<TimeSpan>();
        var seen = default(RectD);
        _tracker.Changed += () =>
        {
            lock (times)
            {
                times.Add(Stopwatch.GetElapsedTime(0));
                seen = _tracker.Where(window)!.Bounds;
            }
        };
        var last = default(RectD);
        for (var i = 1; i <= 200; i++)
        {
            _windows.Move(window, last = Left with { X = Left.X + i });
        }

        Thread.Sleep(100);
        lock (times)
        {
            Assert.Equal(last, seen);
            Assert.All(times.Zip(times.Skip(1)), t => Assert.True((t.Second - t.First).TotalMilliseconds > 7, $"{(t.Second - t.First).TotalMilliseconds} ms"));
        }
    }

    [Fact]
    public void The_order_is_known()
    {
        var below = _windows.Open(Left);
        var above = _windows.Open(Right);
        _windows.PutOnTop(above);
        Assert.Equal(above, _tracker.WindowAt(new(450, 400)));
        Assert.Equal(below, _tracker.WindowAt(new(350, 320)));
        Assert.Equal(0.5, _tracker.VisibleShare(below, new(350, 360, 100, 50)), 6);
        var all = _tracker.All().Select(w => w.Id).ToList();
        Assert.True(all.IndexOf(above) < all.IndexOf(below));

        _windows.PutOnTop(below);
        Assert.Equal(below, _tracker.WindowAt(new(450, 400)));
        Assert.Equal(1, _tracker.VisibleShare(below, new(350, 360, 100, 50)), 6);
    }

    [Fact]
    public void A_closed_window_is_null()
    {
        var window = _windows.Open(Left);
        Assert.NotNull(_tracker.Where(window));
        Thread.Sleep(100);
        using var changed = new ManualResetEventSlim();
        _tracker.Changed += changed.Set;
        _windows.Close(window);
        Assert.Null(_tracker.Where(window));
        Assert.True(changed.Wait(1000, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(_tracker.All(), w => w.Id == window);
    }

    [Fact]
    public void Our_window_is_in_Ours_and_nowhere_else()
    {
        using var tracker = new WindowTracker();
        var window = _windows.Open(Left);
        _windows.PutOnTop(window);
        Assert.DoesNotContain(tracker.All(), w => w.Id == window);
        Assert.NotEqual(window, tracker.WindowAt(new(350, 320)));
        Assert.Equal(0, tracker.VisibleShare(window, Left));
        Assert.Contains(Left, tracker.Ours());

        // For a tracker that takes the window for someone else's.
        Assert.DoesNotContain(Left, _tracker.Ours());
    }

    [Fact]
    public void A_click_through_window_of_ours_is_not_in_it()
    {
        using var tracker = new WindowTracker();
        var window = _windows.Open(Left);
        Assert.Contains(Left, tracker.Ours());
        _windows.LetClicksThrough(window);
        Assert.DoesNotContain(Left, tracker.Ours());
    }

    /// <summary>A picture shows the student's page beneath it, so it covers nothing there.</summary>
    [Fact]
    public void A_window_of_ours_that_is_left_out_of_pictures_is_not_in_it()
    {
        using var tracker = new WindowTracker();
        var window = _windows.Open(Left);
        Assert.Contains(Left, tracker.Ours());
        _windows.LeaveOutOfPictures(window);
        Assert.DoesNotContain(Left, tracker.Ours());
    }

    [Fact]
    public void A_hidden_window_of_ours_is_not_in_it()
    {
        using var tracker = new WindowTracker();
        var window = _windows.Open(Left);
        Assert.Contains(Left, tracker.Ours());
        _windows.Hide(window);
        Assert.DoesNotContain(Left, tracker.Ours());
    }

    /// <summary>Both are asked many times a second while drawings follow a window.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Looking_is_quick(bool ours)
    {
        using var tracker = new WindowTracker();
        _windows.Open(Left);
        tracker.All();
        var times = Enumerable.Range(0, 200).Select(_ =>
        {
            var from = Stopwatch.GetTimestamp();
            _ = ours ? tracker.Ours().Count : tracker.All().Count;
            return Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }).Order().ToList();
        TestContext.Current.TestOutputHelper?.WriteLine($"{(ours ? "Ours" : "All")} with {tracker.All().Count} windows of others: median {times[100]:F2} ms, 95% within {times[190]:F2} ms");
        Assert.True(times[100] < 5, $"{times[100]} ms");
    }
}
