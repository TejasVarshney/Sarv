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
}
