using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Tests;
using Sarv.Windows.Seeing;

namespace Sarv.Windows.Tests;

/// <summary>With a small window of our own on the real screen. Its fields hold made-up words.</summary>
[Collection(ScreenCollection.Name)]
public sealed class PasswordFieldsTests : IDisposable
{
    private const uint IsPassword = 0x20;

    private static readonly RectD Place = new(300, 300, 400, 300);

    private readonly TestWindows _windows = new();
    private readonly WindowTracker _tracker = new(ourProcess: 0);
    private readonly PasswordFields _fields;
    private readonly long _window;

    public PasswordFieldsTests()
    {
        _fields = new PasswordFields(_tracker);
        _window = _windows.Open(Place);
        _windows.Add(_window, "Edit", "open to all", new(20, 30, 100, 25));
        _windows.Add(_window, "Edit", "made up", new(20, 80, 100, 25), IsPassword);
        _windows.PutOnTop(_window);
    }

    private static MonitorInfo Main => Monitors.All().Single(m => m.IsPrimary);

    public void Dispose()
    {
        _tracker.Dispose();
        _windows.Dispose();
    }

    [Fact]
    public async Task Only_password_fields_are_found()
    {
        var found = await Find();
        Assert.Contains(new RectD(321, 381, 100, 25), found);
        Assert.DoesNotContain(found, f => f.Intersect(new RectD(321, 331, 100, 25)).Width > 0);
    }

    [Fact]
    public async Task A_field_under_another_window_is_left_alone()
    {
        var above = _windows.Open(new(310, 370, 200, 60));
        _windows.PutOnTop(above);
        Assert.DoesNotContain(new RectD(321, 381, 100, 25), await Find());
    }

    /// <summary>Otherwise the picture of the board would get black places where nothing is.</summary>
    [Fact]
    public async Task A_field_under_our_own_board_is_left_alone()
    {
        Assert.NotEmpty(await Find());
        var search = new PasswordFields(new UnderBoard(_tracker)).Search(Main);
        await search.Done.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Empty(search.Places);
    }

    /// <summary>The picture shows what is under it. The second one hides our whole window, not only the field.</summary>
    [Theory]
    [InlineData(310, 370, 200, 60)]
    [InlineData(290, 290, 420, 320)]
    public async Task A_field_under_a_window_that_is_left_out_of_pictures_is_found(int x, int y, int width, int height)
    {
        var above = _windows.Open(new(x, y, width, height));
        _windows.LeaveOutOfPictures(above);
        _windows.PutOnTop(above);
        Assert.Contains(new RectD(321, 381, 100, 25), await Find());
    }

    [Theory]
    [InlineData(128, true)]
    [InlineData(255, false)]
    public async Task A_field_under_a_window_is_found_if_that_can_be_seen_through(byte alpha, bool expected)
    {
        var above = _windows.Open(new(310, 370, 200, 60));
        _windows.MakeSeeThrough(above, alpha);
        _windows.PutOnTop(above);
        Assert.Equal(expected, (await Find()).Contains(new RectD(321, 381, 100, 25)));
    }

    [Fact]
    public async Task A_field_reaching_out_of_its_window_ends_at_the_window()
    {
        _windows.Add(_window, "Edit", "made up", new(350, 200, 200, 25), IsPassword);
        var found = await Find();
        Assert.Contains(found, f => f.X == 651 && f.Right <= 700);
    }

    [Fact]
    public async Task A_program_that_hangs_ends_the_search_later_but_its_other_answers_count()
    {
        await Find();
        using (_windows.Hang())
        {
            var clock = Stopwatch.StartNew();
            var search = _fields.Search(Main);
            Assert.True(clock.ElapsedMilliseconds < 50, "searching must not wait");
            await Task.WhenAny(search.Done, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.True(search.Done.IsCompleted, "the search never ends");
        }

        Assert.Contains(new RectD(321, 381, 100, 25), await Find());
    }

    /// <summary>Between the key going down and the picture, the student may have moved or scrolled it.</summary>
    [Fact]
    public async Task A_field_that_moved_while_another_program_hangs_is_found_at_its_new_place()
    {
        await Find();
        using var hanging = new HangingProgram(new(750, 300, 200, 200));
        _ = _fields.Search(Main);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        _windows.Move(_window, Place with { Y = 400 });
        Assert.Contains(new RectD(321, 481, 100, 25), await FindInTime(Main));
    }

    [Fact]
    public async Task Another_monitor_is_searched_while_a_program_on_the_first_one_hangs()
    {
        await Find();
        using var hanging = new HangingProgram(new(750, 300, 200, 200));
        _ = _fields.Search(Main);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        var second = Main with { DeviceName = "second", Bounds = new(0, 0, 720, 700) };
        Assert.Contains(new RectD(321, 381, 100, 25), await FindInTime(second));
    }

    /// <summary>The same windows, with the blackboard above all of them.</summary>
    private sealed class UnderBoard(IWindowTracker inner) : IWindowTracker
    {
        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<WindowPlace> All() => inner.All();

        public long? WindowAt(Pt point) => inner.WindowAt(point);

        public WindowPlace? Where(long windowId) => inner.Where(windowId);

        public double VisibleShare(long windowId, RectD area) => inner.VisibleShare(windowId, area);

        public IReadOnlyList<RectD> Ours() => inner.Ours();

        public bool IsUnderOurs(long windowId, RectD area) => true;

        public void Dispose()
        {
        }
    }

    /// <summary>As long as the picture waits.</summary>
    private async Task<IReadOnlyList<RectD>> FindInTime(MonitorInfo monitor)
    {
        var search = _fields.Search(monitor);
        await Task.WhenAny(search.Done, Task.Delay(300, TestContext.Current.CancellationToken));
        return search.Places;
    }

    /// <summary>The first question to a program can take long, and other programs can be slow to answer.</summary>
    private async Task<IReadOnlyList<RectD>> Find()
    {
        IReadOnlyList<RectD> found = [];
        for (var i = 0; i < 5; i++)
        {
            var search = _fields.Search(Main);
            await search.Done.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            found = search.Places;
            if (found.Any(f => f.Intersect(Place).Width > 0))
            {
                break;
            }
        }

        return found;
    }
}
