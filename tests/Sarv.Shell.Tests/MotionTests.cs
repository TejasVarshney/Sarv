using Sarv.Core.Geometry;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class MotionTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    [Fact]
    public void The_waveform_rises_in_40_ms_and_falls_in_160()
    {
        var meter = new LevelMeter();
        meter.Hear(1);
        Assert.InRange(meter.Step(40 * Ms), 0.6, 0.7); // 63% after its own time
        Assert.InRange(meter.Step(160 * Ms), 0.95, 1);
        meter.Hear(0);
        Assert.InRange(meter.Step(160 * Ms), 0.33, 0.4);
    }

    [Fact]
    public void The_waveform_is_the_same_whatever_the_frame_rate()
    {
        var (slow, fast) = (new LevelMeter(), new LevelMeter());
        slow.Hear(0.8f);
        fast.Hear(0.8f);
        for (var i = 0; i < 10; i++)
        {
            fast.Step(3 * Ms);
        }

        Assert.Equal(slow.Step(30 * Ms), fast.Level, 6);
    }

    [Theory]
    [InlineData(-3f, 0)]
    [InlineData(7f, 1)]
    [InlineData(float.NaN, 0)]
    public void A_level_that_makes_no_sense_stays_between_0_and_1(float level, double end)
    {
        var meter = new LevelMeter();
        meter.Hear(level);
        Assert.Equal(end, meter.Step(5000 * Ms), 3);
    }

    [Fact]
    public void A_short_caption_does_not_move() =>
        Assert.Equal(0, new CaptionMove(40, 40, TimeSpan.FromSeconds(4)).Distance);

    /// <summary>Four lines of 20, two of them in sight, spoken in 4 s: one line a second.</summary>
    [Fact]
    public void A_long_caption_moves_evenly_so_that_the_spoken_line_is_in_sight()
    {
        var move = new CaptionMove(80, 40, TimeSpan.FromSeconds(4));
        Assert.Equal((40, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)), (move.Distance, move.Start, move.End));
    }

    [Theory]
    [InlineData(0, 0, 1920, 1200, false, true)]
    [InlineData(-8, -8, 1936, 1216, true, false)] // maximised, with a taskbar that hides
    [InlineData(0, 0, 1920, 1152, false, false)] // above the taskbar
    [InlineData(1920, 0, 1920, 1200, false, false)] // on the other monitor
    public void Only_a_window_without_a_title_that_covers_the_monitor_is_full_screen(
        double x, double y, double width, double height, bool hasTitle, bool isFullScreen) =>
        Assert.Equal(isFullScreen, FullScreen.Is(new RectD(x, y, width, height), hasTitle, new RectD(0, 0, 1920, 1200), board: null));

    /// <summary>Our own full-screen window does not make it a line, and neither does a game that is under it.</summary>
    [Fact]
    public void The_island_keeps_its_size_over_the_board()
    {
        var (here, other) = (new RectD(0, 0, 1920, 1200), new RectD(1920, 0, 1920, 1200));
        Assert.False(FullScreen.Is(here, hasTitle: false, here, board: here));
        Assert.True(FullScreen.Is(here, hasTitle: false, here, board: other));
    }
}
