using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Tests.Script;

public class ScriptPlacementTests
{
    // Twice as large as the picture, on a monitor to the left.
    private static readonly PixelMap Map = new(new RectD(-2000, 100, 2000, 1000), 1000, 500);

    [Fact]
    public void Shapes_move_and_grow_from_the_picture_to_the_screen()
    {
        Assert.Equal(new Circle(new(-1980, 140), 20, 30, "a", "b"), Map.ToScreen(new Circle(new(10, 20), 10, 15, "a", "b")));
        Assert.Equal(new Box(new(-1980, 140, 60, 80), true, "a", null), Map.ToScreen(new Box(new(10, 20, 30, 40), true, "a", null)));
        Assert.Equal(new Underline(new(-1980, 140), new(-1940, 180), "t"), Map.ToScreen(new Underline(new(10, 20), new(30, 40), "t")));
        Assert.Equal(new WrittenText("F", new(-1980, 140)), Map.ToScreen(new WrittenText("F", new(10, 20))));
        Assert.Equal(new PointedLabel("n", new(-1980, 140), new(-1940, 180)), Map.ToScreen(new PointedLabel("n", new(10, 20), new(30, 40))));
        Assert.Null(((PointedLabel)Map.ToScreen(new PointedLabel("n", new(10, 20), null))!).To);
        var line = (Polyline)Map.ToScreen(new Polyline(PolylineKind.Arrow, [new(10, 20), new(30, 40)], false, "a"))!;
        Assert.Equal([new(-1980, 140), new(-1940, 180)], line.Points);
    }

    /// <summary>As when the AI uses the coordinates of a larger picture. At the edge they would mark the wrong thing.</summary>
    [Fact]
    public void Shapes_outside_the_picture_are_dropped()
    {
        Assert.Null(Map.ToScreen(new Box(new(1002, 100, 50, 30), true, null, null)));
        Assert.Null(Map.ToScreen(new Circle(new(1100, 100), 50, 30, null, null)));
        Assert.Null(Map.ToScreen(new Underline(new(1010, 100), new(1200, 100), null)));
        Assert.NotNull(Map.ToScreen(new Circle(new(1010, 100), 50, 30, null, null)));
        Assert.Equal(new Box(new(-20, 300, 20, 60), true, null, null), Map.ToScreen(new Box(new(990, 100, 50, 30), true, null, null)));
    }

    [Theory]
    [InlineData(1e308)]
    [InlineData(100_000)]
    public void A_circle_far_larger_than_the_screen_is_dropped(double size) =>
        Assert.Null(Map.ToScreen(new Circle(new(100, 100), size, size, null, null)));

    [Fact]
    public void Commands_without_a_place_on_the_screen_stay_as_they_are()
    {
        var say = new Say("hi");
        var sketch = new Sketch(10, 10, [new Circle(new(1, 1), 1, 1, null, null)]);
        Assert.Same(say, Map.ToScreen(say));
        Assert.Same(sketch, Map.ToScreen(sketch));
    }

    public static TheoryData<ScriptCommand> EveryScreenCommand => [.. ScreenCommands];

    private static readonly ScriptCommand[] ScreenCommands =
    [
        new Circle(new(501.5, 300), 40, 25, "केंद्रक", "Nucleus"),
        new Box(new(100, 50, 333, 77), true, "a", "b"),
        new Underline(new(10, 20), new(700, 21), "t"),
        new Polyline(PolylineKind.Path, [new(1, 2), new(300, 400), new(1500, 800)], true, "p"),
        new WrittenText("F = ma", new(900, 13)),
        new PointedLabel("n", new(5, 6), new(700, 800)),
        new PointedLabel("n", new(5, 6), null),
    ];

    [Theory]
    [MemberData(nameof(EveryScreenCommand))]
    public void To_the_screen_and_back_gives_the_same_place(ScriptCommand command)
    {
        var map = PixelMap.For(new(@"\\.\DISPLAY2", new RectD(-1920, 40, 2560, 1440), 1.5, false));
        var back = map.ToPicture(map.ToScreen(command)!);
        Assert.Equal(command.GetType(), back.GetType());
        Assert.Equal(Numbers(command).Length, Numbers(back).Length);
        Assert.All(Numbers(command).Zip(Numbers(back)), n => Assert.Equal(n.First, n.Second, 0.01));
        Assert.Equal(Texts(command), Texts(back));
    }

    [Theory]
    [MemberData(nameof(EveryScreenCommand))]
    public void Moved_moves_every_point_and_keeps_the_size(ScriptCommand command)
    {
        var (before, after) = (command.Area()!.Value, command.Moved(new(10, -300)).Area()!.Value);
        Assert.Equal(before.X + 10, after.X, 1e-9);
        Assert.Equal(before.Y - 300, after.Y, 1e-9);
        Assert.Equal(before.Width, after.Width, 1e-9);
        Assert.Equal(before.Height, after.Height, 1e-9);
        Assert.Equal(Texts(command), Texts(command.Moved(new(10, -300))));
    }

    [Fact]
    public void Area_covers_the_shape()
    {
        Assert.Equal(new RectD(461.5, 275, 80, 50), ScreenCommands[0].Area());
        Assert.Equal(new RectD(100, 50, 333, 77), ScreenCommands[1].Area());
        Assert.Equal(new RectD(10, 20, 690, 1), ScreenCommands[2].Area());
        Assert.Equal(new RectD(1, 2, 1499, 798), ScreenCommands[3].Area());
        Assert.Equal(new RectD(900, 13, 0, 0), ScreenCommands[4].Area());
        Assert.Equal(new RectD(5, 6, 695, 794), ScreenCommands[5].Area());
        Assert.Null(new Say("hi").Area());
    }

    [Fact]
    public void A_line_is_what_the_parser_reads()
    {
        foreach (var command in ScreenCommands)
        {
            var line = ScriptWriter.Line(command);
            Assert.DoesNotContain('\n', line);
            Assert.Equal(line, ScriptWriter.Line(Assert.Single(new ScriptParser().Feed(line + "\n"))));
        }

        Assert.Contains("केंद्रक", ScriptWriter.Line(ScreenCommands[0]));
    }

    private static double[] Numbers(ScriptCommand command) =>
        [.. System.Text.RegularExpressions.Regex.Matches(ScriptWriter.Line(command), @"-?\d+(\.\d+)?([eE][-+]?\d+)?").Select(m => double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture))];

    private static string Texts(ScriptCommand command) =>
        System.Text.RegularExpressions.Regex.Replace(ScriptWriter.Line(command), @"-?\d+(\.\d+)?([eE][-+]?\d+)?", "#");
}
