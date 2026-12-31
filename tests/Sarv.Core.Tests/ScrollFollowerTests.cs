using Sarv.Core.Geometry;
using Sarv.Core.Tracking;
using static Sarv.Core.Tests.Tracking.TestPages;

namespace Sarv.Core.Tests.Tracking;

public class ScrollFollowerTests
{
    private static readonly GrayFrame P = Page(1);

    [Fact]
    public void Follows_off_the_screen_and_back()
    {
        var f = new ScrollFollower(View(P, 0, 0), new RectD(100, 300, 200, 100));
        foreach (var y in new[] { 200, 400, 600 })
        {
            f.Update(View(P, 0, y));
        }

        Assert.Equal(FollowState.OffScreen, f.State);
        foreach (var y in new[] { 400, 200, 0 })
        {
            f.Update(View(P, 0, y));
        }

        Assert.Equal((FollowState.Following, new Pt(0, 0)), (f.State, f.Offset));
    }

    [Fact]
    public void Follows_further_than_one_screen()
    {
        var f = new ScrollFollower(View(P, 0, 0), new RectD(100, 300, 200, 100));
        for (var y = 0; y <= 2000; y += 250)
        {
            f.Update(View(P, 0, y));
        }

        Assert.Equal((FollowState.OffScreen, new Pt(0, -2000)), (f.State, f.Offset));
    }

    [Fact]
    public void Is_lost_when_the_page_changes_and_recovers_when_it_returns()
    {
        var f = new ScrollFollower(View(P, 0, 0), new RectD(100, 300, 200, 100));
        Assert.Equal(FollowState.Lost, f.Update(View(Page(99), 0, 0)));
        Assert.Equal(FollowState.Following, f.Update(View(P, 0, 0)));
    }

    [Fact]
    public void Recovers_from_the_first_picture_when_the_way_back_was_not_seen()
    {
        var f = new ScrollFollower(View(P, 0, 0), new RectD(100, 300, 200, 100));
        for (var y = 0; y <= 2000; y += 250)
        {
            f.Update(View(P, 0, y));
        }

        Assert.Equal(FollowState.Following, f.Update(View(P, 0, 30)));
        Assert.Equal(new Pt(0, -30), f.Offset);
    }

    [Fact]
    public void Follows_a_big_jump_right_after_a_smaller_scroll()
    {
        // 1180 is more than a screen from the start, but only 780 from the last place seen.
        var f = new ScrollFollower(View(P, 0, 0), new RectD(100, 300, 200, 100));
        f.Update(View(P, 0, 400));
        f.Update(View(P, 0, 1180));
        Assert.Equal((FollowState.OffScreen, new Pt(0, -1180)), (f.State, f.Offset));
    }
}
