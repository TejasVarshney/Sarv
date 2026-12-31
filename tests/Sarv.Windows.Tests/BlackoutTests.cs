using Sarv.Core.Geometry;
using Sarv.Windows.Seeing;

namespace Sarv.Windows.Tests;

public class BlackoutTests
{
    /// <summary>Left of and above the main monitor.</summary>
    private static readonly MonitorInfo Monitor = new("L", new RectD(-200, -50, 200, 100), 1.5, false);

    [Fact]
    public void Four_pixels_on_every_side_are_black_as_well()
    {
        var painted = Blackout.Paint(White(), [new(-150, -20, 30, 10)]);
        Assert.Equal(new RectD(46, 26, 38, 18), BlackPart(painted));
    }

    [Fact]
    public void Half_pixels_are_rounded_outwards()
    {
        var painted = Blackout.Paint(White(), [new(-150.5, -20.5, 31, 11)]);
        Assert.Equal(new RectD(45, 25, 40, 20), BlackPart(painted));
    }

    [Fact]
    public void A_field_partly_outside_is_clipped()
    {
        Assert.Equal(new RectD(0, 0, 14, 14), BlackPart(Blackout.Paint(White(), [new(-220, -80, 30, 40)])));
        Assert.Equal(new RectD(186, 86, 14, 14), BlackPart(Blackout.Paint(White(), [new(-10, 40, 500, 500)])));
    }

    [Fact]
    public void The_picture_it_was_made_from_stays_as_it_is()
    {
        var frame = White();
        Assert.NotSame(frame, Blackout.Paint(frame, [new(-150, -20, 30, 10)]));
        Assert.All(frame.Bgra, b => Assert.Equal(255, b));
    }

    [Fact]
    public void Without_a_field_on_this_monitor_nothing_is_copied()
    {
        var frame = White();
        Assert.Same(frame, Blackout.Paint(frame, []));
        Assert.Same(frame, Blackout.Paint(frame, [new(500, 500, 30, 10), new(-100, 0, 0, 0)]));
    }

    private static CapturedFrame White()
    {
        // Eight unused bytes at the end of each row.
        var pixels = new byte[(200 * 4 + 8) * 100];
        Array.Fill(pixels, (byte)255);
        return new(pixels, 200, 100, (200 * 4) + 8, Monitor);
    }

    private static RectD BlackPart(CapturedFrame frame)
    {
        var black = (from y in Enumerable.Range(0, frame.Height)
                     from x in Enumerable.Range(0, frame.Width)
                     let i = (y * frame.Stride) + (x * 4)
                     where frame.Bgra[i] == 0 && frame.Bgra[i + 1] == 0 && frame.Bgra[i + 2] == 0
                     select (x, y)).ToList();
        var part = new RectD(black.Min(p => p.x), black.Min(p => p.y), black.Max(p => p.x) - black.Min(p => p.x) + 1, black.Max(p => p.y) - black.Min(p => p.y) + 1);
        Assert.Equal(part.Width * part.Height, black.Count);
        return part;
    }
}
