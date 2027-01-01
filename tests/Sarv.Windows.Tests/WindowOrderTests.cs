using Sarv.Core.Geometry;
using Sarv.Windows.Seeing;

namespace Sarv.Windows.Tests;

public class WindowOrderTests
{
    private static readonly RectD Area = new(100, 100, 200, 100);

    [Fact]
    public void A_window_alone_is_seen_in_full() => Assert.Equal(1, Order(Window(1, 0, 0, 1000, 1000)).VisibleShare(1, Area));

    [Fact]
    public void Half_covered() =>
        Assert.Equal(0.5, Order(Window(2, 200, 0, 500, 500), Window(1, 0, 0, 1000, 1000)).VisibleShare(1, Area), 6);

    [Fact]
    public void Fully_covered() =>
        Assert.Equal(0, Order(Window(2, 50, 50, 500, 500), Window(1, 0, 0, 1000, 1000)).VisibleShare(1, Area));

    /// <summary>Each covers 100x100 of the 200x100, and they share 50x100: 50 are left.</summary>
    [Fact]
    public void Covered_by_two_that_overlap_each_other() =>
        Assert.Equal(0.25, Order(Window(3, 100, 0, 100, 900), Window(2, 150, 0, 100, 900), Window(1, 0, 0, 1000, 1000)).VisibleShare(1, Area), 6);

    [Fact]
    public void Windows_below_do_not_cover() =>
        Assert.Equal(1, Order(Window(1, 0, 0, 1000, 1000), Window(2, 0, 0, 1000, 1000)).VisibleShare(1, Area));

    [Fact]
    public void Parts_outside_the_window_are_not_seen() => Assert.Equal(0.5, Order(Window(1, 0, 0, 200, 1000)).VisibleShare(1, Area), 6);

    /// <summary>The drawings are a window over the whole screen that lets clicks through.</summary>
    [Fact]
    public void Ours_are_the_places_of_our_windows_without_the_drawings()
    {
        ListedWindow Mine(int x) => Window(x, x, 0, 50, 50) with { IsOurs = true };
        var order = Order(
            Mine(10) with { IsClickThrough = true }, Mine(20), Mine(30) with { IsMinimised = true }, Mine(40) with { IsCloaked = true }, Window(1, 0, 0, 1000, 1000));
        Assert.Equal([new RectD(20, 0, 50, 50)], order.Ours);
    }

    /// <summary>The blackboard covers what is below it also in a picture, other than the rest of our windows.</summary>
    [Fact]
    public void Under_ours_is_only_what_one_of_our_windows_hides_in_full()
    {
        var board = Window(9, 0, 0, 1000, 1000) with { IsOurs = true, HidesBelow = true };
        var page = Window(1, 0, 0, 1000, 1000);
        Assert.True(Order(board, page).IsUnderOurs(1, Area));
        Assert.False(Order(page, board).IsUnderOurs(1, Area));
        Assert.False(Order(board with { HidesBelow = false }, page).IsUnderOurs(1, Area));
        Assert.False(Order(board with { IsClickThrough = true }, page).IsUnderOurs(1, Area));
        Assert.False(Order(board with { IsOurs = false }, page).IsUnderOurs(1, Area));
        Assert.False(Order(board, page).IsUnderOurs(1, new(900, 100, 200, 100)));
    }

    [Fact]
    public void Others_lie_over_the_board_only_when_they_can_be_seen_there()
    {
        var board = Window(9, 0, 0, 1000, 1000) with { IsOurs = true, HidesBelow = true };
        var note = Window(1, 900, 900, 300, 300);
        Assert.True(Over(note, board));
        Assert.False(Over(board, note));
        Assert.False(Over(note with { IsOurs = true }, board));
        Assert.False(Over(note with { IsClickThrough = true }, board));
        Assert.False(Over(note with { IsCloaked = true }, board));
        Assert.False(Over(note with { IsMinimised = true }, board));
        Assert.False(Over(Window(1, 1000, 0, 500, 500), board));

        static bool Over(params ListedWindow[] windows) => Order(windows).HasOthersOver(9, new(0, 0, 1000, 1000));
    }

    /// <summary>An underline has no height.</summary>
    [Fact]
    public void A_thin_area_counts_as_well()
    {
        var order = Order(Window(2, 200, 0, 500, 500), Window(1, 0, 0, 1000, 1000));
        Assert.Equal(0.5, order.VisibleShare(1, new(100, 150, 200, 0)), 6);
    }

    [Fact]
    public void Ours_click_through_cloaked_and_minimised_windows_cover_nothing()
    {
        var order = Order(
            Window(9, 0, 0, 1000, 1000) with { IsOurs = true },
            Window(8, 0, 0, 1000, 1000) with { IsClickThrough = true },
            Window(7, 0, 0, 1000, 1000) with { IsCloaked = true },
            Window(6, 0, 0, 1000, 1000) with { IsMinimised = true },
            Window(1, 0, 0, 1000, 1000));
        Assert.Equal(1, order.VisibleShare(1, Area));
        Assert.Equal(1, order.WindowAt(new(150, 150)));
        Assert.Equal([6, 1], order.All.Select(w => w.Id));
        Assert.True(order.All[0].Minimised);
    }

    [Fact]
    public void The_topmost_window_is_found()
    {
        var order = Order(Window(2, 200, 0, 500, 500), Window(1, 0, 0, 1000, 1000));
        Assert.Equal(2, order.WindowAt(new(200, 10)));
        Assert.Equal(1, order.WindowAt(new(199, 10)));
        Assert.Null(order.WindowAt(new(1500, 10)));
    }

    [Fact]
    public void An_unknown_or_minimised_window_shows_nothing()
    {
        Assert.Equal(0, Order().VisibleShare(1, Area));
        Assert.Equal(0, Order(Window(1, 0, 0, 1000, 1000) with { IsMinimised = true }).VisibleShare(1, Area));
    }

    private static WindowOrder Order(params ListedWindow[] windows) => new(windows);

    private static ListedWindow Window(long id, double x, double y, double width, double height) => new(id, new(x, y, width, height));
}
