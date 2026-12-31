using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Ink.Tests;

/// <summary>How the pen moves: slower where a hand is slower, and thinner where it is fast.</summary>
public class HandTests
{
    private static readonly InkStyle One = new("#FF3B6B", 1);
    private static readonly InkStyle Two = new("#FF3B6B", 2);

    [Fact]
    public void The_pen_slows_at_the_ends_and_in_tight_curves()
    {
        var line = new StrokeClock([Straight(600)], One);
        var total = line.Duration;
        Assert.InRange(TimeAt(line, 60) / total, 0.14, 0.4);
        Assert.InRange(1 - (TimeAt(line, 540) / total), 0.14, 0.4);

        // Out, round a bend of 12 px, and back.
        var bend = Enumerable.Range(0, 13).Select(i => Math.PI * i / 12).Select(a => new Pt(300 + (12 * Math.Sin(a)), 12 - (12 * Math.Cos(a))));
        var hairpin = new StrokeClock([Stroke.Through([new(0, 0), .. bend, new(0, 24)], 4)], One);
        var inBend = TimeAt(hairpin, 319) - TimeAt(hairpin, 319 - 15);
        var onStraight = TimeAt(hairpin, 175) - TimeAt(hairpin, 160);
        Assert.True(inBend > onStraight * 1.5, $"{inBend} in the bend, {onStraight} on the straight");
    }

    [Theory]
    [InlineData(30, 1)]
    [InlineData(600, 1)]
    [InlineData(1200, 1)]
    [InlineData(1200, 2)]
    public void A_stroke_takes_the_time_a_hand_takes(double length, double scale)
    {
        var expected = 0.12 + (length / (1100 * scale));
        Assert.InRange(new StrokeClock([Straight(length)], One with { Scale = scale }).Duration.TotalSeconds, expected * 0.9, expected * 1.1);
    }

    [Theory]
    [MemberData(nameof(LongShapes))]
    public void A_long_shape_never_takes_over_1_5_s(ScriptCommand shape)
    {
        using var ink = new PreparedInk(shape, 7, One);
        Assert.InRange(ink.Duration.TotalSeconds, 0.5, 1.5001);
    }

    public static TheoryData<ScriptCommand> LongShapes => new((ScriptCommand[])
    [
        new Circle(new(900, 600), 900, 550, null, null),
        new Box(new(0, 0, 1900, 1100), false, null, null),
        new Box(new(0, 0, 1900, 1100), true, null, null),
        new Polyline(PolylineKind.Path, [.. Enumerable.Range(0, 200).Select(i => new Pt(i % 2 * 1500, i * 5))], false, null),
    ]);

    [Theory]
    [InlineData("Nucleus", 0.3, 1)]
    [InlineData("This is a long note about the cell wall, the nucleus and everything in between, written in one go by hand.", 2, 2.5001)]
    [InlineData("प्रकाश संश्लेषण में पौधे सूर्य के प्रकाश से अपना भोजन बनाते हैं और ऑक्सीजन छोड़ते हैं, जिससे हम साँस लेते हैं।", 2, 2.5001)]
    public void Text_never_takes_over_2_5_s(string text, double least, double most)
    {
        using var ink = new PreparedInk(new WrittenText(text, new(0, 0)), 7, One);
        Assert.InRange(ink.Duration.TotalSeconds, least, most);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(99)]
    [InlineData(-5)]
    public void A_circle_overshoots_its_start(int seed)
    {
        var stroke = StrokeBuilder.Build(new Circle(new(0, 0), 100, 100, null, null), seed)[0];
        double turned = 0, passed = 0;
        for (var i = 1; i < stroke.Points.Count; i++)
        {
            var (a, b) = (stroke.Points[i - 1], stroke.Points[i]);
            turned += Math.Atan2((a.X * b.Y) - (a.Y * b.X), (a.X * b.X) + (a.Y * b.Y));
            passed += Math.Abs(turned) > Math.Tau ? Stroke.Distance(a, b) : 0;
        }

        Assert.InRange(passed / stroke.Length, 0.04, 0.12);

        // Where the end passes the start, the two lines lie beside each other.
        var start = stroke.Points[0];
        Assert.InRange(stroke.Points.Skip(stroke.Points.Count / 2).Min(p => Stroke.Distance(p, start)), 1, 6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void The_pen_is_thinner_when_fast(double scale)
    {
        using var ink = new PreparedInk(new Circle(new(300, 300), 150, 100, null, null), 7, One with { Scale = scale });
        var widths = ink.Strokes[0].Widths;
        Assert.All(widths, w => Assert.InRange(w / (4 * scale), 0.75, 1.15));
        Assert.True(widths.Max() / widths.Min() > 1.2, "The width hardly changes.");
        Assert.All(widths.Zip(widths.Skip(1)), w => Assert.InRange(w.Second / w.First, 1 / 1.05, 1.05));

        // Slow at the start, fast in the middle.
        Assert.True(widths[0] > widths[widths.Count / 2]);
    }

    [Fact]
    public void Twice_the_scale_gives_twice_the_pen_and_text()
    {
        var command = new Circle(new(300, 300), 100, 100, "Nucleus केंद्रक", null);
        using var one = new PreparedInk(command, 7, One);
        using var two = new PreparedInk(command, 7, Two);
        Assert.Equal(2, two.Strokes[0].Widths.Max() / one.Strokes[0].Widths.Max(), 0.01);
        Assert.Equal(2, two.LabelSize.X / one.LabelSize.X, 0.05f);
        Assert.Equal(2, two.LabelSize.Y / one.LabelSize.Y, 0.05f);
    }

    /// <summary>The board shows what a fine pen drew three times as large. Half a pixel off is not seen.</summary>
    [Fact]
    public void A_small_circle_of_a_fine_pen_has_no_corners()
    {
        using var ink = new PreparedInk(new Circle(new(0, 0), 14, 14, null, null), 7, One with { Scale = 0.45 });
        var points = ink.Strokes[0].Points;
        Assert.All(points.Zip(points.Skip(1)), p =>
        {
            var half = Stroke.Distance(p.First, p.Second) / 2;
            Assert.InRange((14 - Math.Sqrt((14 * 14) - (half * half))) * 3, 0, 0.25);
        });
    }

    [Fact]
    public void A_highlight_keeps_straight_edges()
    {
        using var ink = new PreparedInk(new Box(new(10, 10, 200, 90), true, null, null), 7, One);
        Assert.All(ink.Strokes, s => Assert.Single(s.Widths.Distinct()));
        Assert.Equal(new RectD(10, 10, 200, 90), ink.Bounds(null));
    }

    /// <summary>The page follower leaves out what is under our ink, so every bit of ink has to be known.</summary>
    [Fact]
    public void The_pieces_cover_all_ink()
    {
        using var ink = new PreparedInk(new Circle(new(300, 200), 80, 50, "Label", null), 7, One);
        var pieces = ink.Pieces(new Pt(400, 90)).ToList();
        foreach (var (at, width) in ink.Strokes[0].Points.Zip(ink.Strokes[0].Widths))
        {
            Assert.Contains(pieces, p => p.X <= at.X - (width / 2) && p.Y <= at.Y - (width / 2) && p.Right >= at.X + (width / 2) && p.Bottom >= at.Y + (width / 2));
        }

        Assert.Contains(pieces, p => p.Contains(new(401, 91)) && p.Width >= ink.LabelSize.X);
        Assert.All(pieces.SkipLast(1), p => Assert.InRange(p.Width * p.Height, 1, 400));
    }

    private static Stroke Straight(double length) => Stroke.Through([new(0, 0), new(length, 0)], 4);

    private static TimeSpan TimeAt(StrokeClock clock, double length)
    {
        var at = TimeSpan.Zero;
        while (clock.VisibleLength(0, at) < length)
        {
            at += TimeSpan.FromMilliseconds(0.2);
        }

        return at;
    }
}
