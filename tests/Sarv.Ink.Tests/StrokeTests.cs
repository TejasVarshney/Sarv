using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Ink.Tests;

public class StrokeTests
{
    private static readonly Circle C = new(new(300, 200), 80, 50, null, null);

    [Fact]
    public void The_same_seed_draws_the_same_circle() =>
        Assert.Equal(StrokeBuilder.Build(C, 7)[0].Points, StrokeBuilder.Build(C, 7)[0].Points);

    [Fact]
    public void Another_seed_draws_it_a_little_differently() =>
        Assert.NotEqual(StrokeBuilder.Build(C, 7)[0].Points, StrokeBuilder.Build(C, 8)[0].Points);

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(12345)]
    [InlineData(-1)]
    public void A_hand_drawn_circle_stays_close_to_the_real_one(int seed) =>
        Assert.All(StrokeBuilder.Build(new Circle(new(0, 0), 100, 100, null, null), seed)[0].Points,
            p => Assert.InRange(Math.Sqrt((p.X * p.X) + (p.Y * p.Y)), 94, 106));

    [Fact]
    public void A_circle_goes_all_the_way_round()
    {
        var points = StrokeBuilder.Build(C, 7)[0].Points;
        Assert.InRange(points.Min(p => p.X), 215, 225);
        Assert.InRange(points.Max(p => p.X), 375, 385);
        Assert.InRange(points.Min(p => p.Y), 147, 153);
        Assert.InRange(points.Max(p => p.Y), 247, 253);
    }

    [Fact]
    public void The_length_of_a_stroke_is_measured_along_it() =>
        Assert.Equal(7, Stroke.Through([new(0, 0), new(3, 0), new(3, 4)], 5).Length);

    [Fact]
    public void An_arrow_has_its_head_at_the_last_point()
    {
        var strokes = StrokeBuilder.Build(new Polyline(PolylineKind.Arrow, [new(0, 0), new(200, 0)], false, null), 7);
        Assert.Equal(2, strokes.Count);
        Assert.InRange(strokes[0].Points[^1].X, 199, 201);
        Assert.Contains(strokes[1].Points, p => Math.Abs(p.X - 200) < 1 && Math.Abs(p.Y) < 1);
        Assert.All(strokes[1].Points, p => Assert.InRange(p.X, 160, 201));
    }

    [Fact]
    public void A_closed_path_ends_where_it_began()
    {
        var points = StrokeBuilder.Build(new Polyline(PolylineKind.Path, [new(0, 0), new(100, 0), new(100, 100)], true, null), 7)[0].Points;
        Assert.InRange(points[^1].X, -3, 3);
        Assert.InRange(points[^1].Y, -3, 3);
    }

    [Fact]
    public void A_highlight_covers_its_box()
    {
        var strokes = StrokeBuilder.Build(new Box(new(10, 10, 200, 90), true, null, null), 7);
        Assert.Equal(90, strokes.Sum(s => s.Width), 1.0);
        Assert.All(strokes, s => Assert.InRange(s.Length, 190, 215));
    }

    [Fact]
    public void A_label_line_ends_at_what_it_names()
    {
        var line = Assert.Single(StrokeBuilder.Build(new PointedLabel("Nucleus", new(300, 100), new(100, 300)), 7));
        Assert.InRange(line.Points[^1].X, 99, 101);
        Assert.InRange(line.Points[^1].Y, 299, 301);
    }

    [Fact]
    public void Commands_without_shapes_have_no_strokes()
    {
        Assert.Empty(StrokeBuilder.Build(new Say("hi"), 7));
        Assert.Empty(StrokeBuilder.Build(new WrittenText("hi", new(0, 0)), 7));
        Assert.Empty(StrokeBuilder.Build(new PointedLabel("hi", new(0, 0), null), 7));
    }

    [Fact]
    public void Strokes_are_drawn_one_after_another()
    {
        var clock = new StrokeClock([S(900), S(900)]);
        Assert.Equal(450, clock.VisibleLength(0, TimeSpan.FromSeconds(.5)), 1.0);
        Assert.Equal(0, clock.VisibleLength(1, TimeSpan.FromSeconds(.5)));
        Assert.Equal(TimeSpan.FromSeconds(2), clock.Duration);
    }

    [Fact]
    public void Finished_strokes_stay_whole()
    {
        var clock = new StrokeClock([S(900), S(300)]);
        Assert.Equal(900, clock.VisibleLength(0, TimeSpan.FromHours(1)));
        Assert.Equal(300, clock.VisibleLength(1, TimeSpan.FromHours(1)));
    }

    private static Stroke S(double length) => new([new(0, 0), new(length, 0)], 5, length);
}
