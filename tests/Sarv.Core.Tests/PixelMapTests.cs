using Sarv.Core.Geometry;

namespace Sarv.Core.Tests;

public class PixelMapTests
{
    private static MonitorInfo Left => new("L", new RectD(-2560, 100, 2560, 1440), 1.5, false);

    [Fact]
    public void Large_screens_shrink_to_1568_on_the_long_edge()
    {
        var map = PixelMap.For(new("P", new RectD(0, 0, 1920, 1200), 1.25, true));
        Assert.Equal((1568, 980), (map.ImageWidth, map.ImageHeight));
    }

    [Fact]
    public void Small_screens_are_not_enlarged() =>
        Assert.Equal(1280, PixelMap.For(new("S", new RectD(0, 0, 1280, 800), 1, true)).ImageWidth);

    [Fact]
    public void Maps_to_a_monitor_left_of_the_main_one()
    {
        var p = PixelMap.For(Left).ToScreen(new Pt(784, 441));
        Assert.Equal(-1280, p.X, 1.0);
        Assert.Equal(820, p.Y, 1.0);
    }

    [Fact]
    public void Points_outside_the_picture_stay_on_the_monitor() =>
        Assert.Equal(new Pt(0, 1540), PixelMap.For(Left).ToScreen(new Pt(99999, 99999)));

    [Fact]
    public void A_screen_point_maps_to_the_picture_and_back()
    {
        var map = PixelMap.For(Left);
        var back = map.ToScreen(map.ToImage(new Pt(-1000, 700)));
        Assert.Equal(-1000, back.X, 1e-6);
        Assert.Equal(700, back.Y, 1e-6);
    }
}
