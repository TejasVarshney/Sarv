using Sarv.Core.Geometry;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class IslandShapeTests
{
    private static readonly MonitorInfo Monitor = new("m", new(-1920, 40, 1920, 1200), 1.25, false);

    [Fact]
    public void A_spring_arrives_in_350_ms_and_never_goes_too_far()
    {
        var spring = new Spring(44) { Target = 560 };
        var highest = 0.0;
        for (var i = 0; i < 35; i++)
        {
            spring.Step(TimeSpan.FromMilliseconds(10));
            highest = Math.Max(highest, spring.Value);
        }

        Assert.InRange(spring.Value, 554, 560);
        Assert.True(highest <= 560);
        for (var i = 0; i < 40 && !spring.IsAtRest; i++)
        {
            spring.Step(TimeSpan.FromMilliseconds(10));
        }

        Assert.Equal((true, 560), (spring.IsAtRest, spring.Value));
    }

    [Fact]
    public void A_spring_gives_the_same_whatever_the_frame_rate()
    {
        var (slow, fast) = (new Spring(0) { Target = 100 }, new Spring(0) { Target = 100 });
        slow.Step(TimeSpan.FromMilliseconds(120));
        for (var i = 0; i < 20; i++)
        {
            fast.Step(TimeSpan.FromMilliseconds(6));
        }

        Assert.Equal(slow.Value, fast.Value, 6);
    }

    [Fact]
    public void A_spring_that_gets_a_new_target_keeps_its_speed()
    {
        var spring = new Spring(0) { Target = 100 };
        spring.Step(TimeSpan.FromMilliseconds(60));
        var before = spring.Value;
        spring.Target = 0;
        spring.Step(TimeSpan.FromMilliseconds(5));
        Assert.True(spring.Value > before);
    }

    /// <summary>The compositor plays these steps, so they have to be the spring itself.</summary>
    [Fact]
    public void The_steps_ahead_are_where_the_spring_will_be_and_end_at_the_target()
    {
        var spring = new Spring(0) { Target = 100 };
        spring.Step(TimeSpan.FromMilliseconds(50));
        var ahead = spring.Ahead(TimeSpan.FromMilliseconds(10));
        Assert.Equal(spring.Value, ahead[0]);
        Assert.Equal(100, ahead[^1]);
        Assert.InRange(ahead.Count, 30, 90);
        Assert.Equal(ahead[2], spring.After(TimeSpan.FromMilliseconds(20)), 6);
        for (var i = 1; i <= 12; i++)
        {
            spring.Step(TimeSpan.FromMilliseconds(10));
            Assert.Equal(spring.Value, ahead[i], 6);
        }
    }

    [Fact]
    public void Jumping_ends_all_movement()
    {
        var spring = new Spring(0) { Target = 100 };
        spring.Step(TimeSpan.FromMilliseconds(60));
        spring.JumpTo(30);
        spring.Step(TimeSpan.FromMilliseconds(60));
        Assert.Equal((30, true), (spring.Value, spring.IsAtRest));
    }

    [Fact]
    public void The_window_hangs_from_the_middle_of_the_top_edge()
    {
        var window = new IslandPlace(Monitor.Bounds, Monitor.Scale).Window;
        Assert.Equal(-960, window.X + (window.Width / 2), 1.0);
        Assert.Equal(40, window.Y);
        Assert.True(window.Width >= 560 * 1.25);
    }

    [Fact]
    public void The_window_is_never_wider_than_the_monitor()
    {
        var place = new IslandPlace(new(0, 0, 800, 600), 2);
        Assert.InRange(place.Window.Width, 1, 800);
        Assert.Equal(560, new IslandPlace(Monitor.Bounds, 1.25).Widest);
    }

    /// <summary>It lies over the blackboard too, whose button is in the corner: 44 wide, and 14 from the edge.</summary>
    [Fact]
    public void The_widest_pill_leaves_the_boards_close_button_free()
    {
        var place = new IslandPlace(new(0, 0, 800, 600), 2);
        var pill = place.InWindow(new(place.Widest, 40, IslandPlace.FromTop));
        Assert.InRange(place.Window.X + pill.Right, 0, 800 - ((14 + 44) * 2));
        Assert.True(place.Widest > 200);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(2)]
    public void The_cut_leaves_one_pixel_round_the_pill_and_stays_in_the_window(double scale)
    {
        var place = new IslandPlace(new(0, 0, 1920, 1200), scale);
        foreach (var pill in new Pill[] { new(44, 12, 12), new(560, 40, 12), new(333.3, 77.7, 12), new(80, 3, 0) })
        {
            var (cut, exact) = (place.Cut(pill), place.InWindow(pill));
            Assert.InRange(exact.X - cut.X, 1, 2);
            Assert.InRange(cut.Right - exact.Right, 1, 2);
            Assert.InRange(cut.Bottom - exact.Bottom, 1, 2);
            Assert.True(cut.Y == 0 || exact.Y - cut.Y is >= 1 and <= 2);
            Assert.True(cut.X >= 0 && cut.Right <= place.Window.Width);
        }
    }
}
