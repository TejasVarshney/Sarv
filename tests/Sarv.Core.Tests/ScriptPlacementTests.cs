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
        Assert.Null(((PointedLabel)Map.ToScreen(new PointedLabel("n", new(10, 20), null))).To);
        var line = (Polyline)Map.ToScreen(new Polyline(PolylineKind.Arrow, [new(10, 20), new(30, 40)], false, "a"));
        Assert.Equal([new(-1980, 140), new(-1940, 180)], line.Points);
    }

    [Fact]
    public void Commands_without_a_place_on_the_screen_stay_as_they_are()
    {
        var say = new Say("hi");
        var sketch = new Sketch(10, 10, [new Circle(new(1, 1), 1, 1, null, null)]);
        Assert.Same(say, Map.ToScreen(say));
        Assert.Same(sketch, Map.ToScreen(sketch));
    }
}
