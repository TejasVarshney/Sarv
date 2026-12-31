using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Ink.Tests;

public class LabelPlacerTests
{
    private static readonly RectD Monitor = new(0, 0, 1000, 800);
    private static readonly Vector2 Size = new(80, 30);

    [Fact]
    public void Above_when_free() =>
        Assert.Equal(new RectD(460, 314, 80, 30), LabelPlacer.Place(Round(500, 400), Size, Monitor, []));

    [Fact]
    public void Below_at_the_top_edge() =>
        Assert.Equal(new RectD(460, 106, 80, 30), LabelPlacer.Place(Round(500, 50), Size, Monitor, []));

    [Fact]
    public void Not_on_another_label()
    {
        var above = LabelPlacer.Place(Round(500, 400), Size, Monitor, []);
        var below = LabelPlacer.Place(Round(500, 400), Size, Monitor, [above]);
        var right = LabelPlacer.Place(Round(500, 400), Size, Monitor, [above, below]);
        var left = LabelPlacer.Place(Round(500, 400), Size, Monitor, [above, below, right]);
        Assert.Equal(new RectD(460, 456, 80, 30), below);
        Assert.Equal(new RectD(556, 385, 80, 30), right);
        Assert.Equal(new RectD(364, 385, 80, 30), left);
    }

    [Fact]
    public void A_little_further_off_when_the_nearest_places_are_taken()
    {
        // These reach 5 px further than the first gap, so twice the gap is free.
        RectD[] taken = [new(400, 300, 200, 40), new(400, 455, 200, 40), new(555, 300, 100, 200), new(345, 300, 100, 200)];
        var place = LabelPlacer.Place(Round(500, 400), new(20, 5), Monitor, [new(400, 341, 200, 5), .. taken[1..]]);
        Assert.Equal(new RectD(490, 333, 20, 5), place);
    }

    [Fact]
    public void The_gap_grows_with_the_scale() =>
        Assert.Equal(new RectD(460, 308, 80, 30), LabelPlacer.Place(Round(500, 400), Size, Monitor, [], 2));

    [Fact]
    public void With_no_free_place_it_covers_as_little_as_it_can()
    {
        // All is taken, but twice so everywhere except on the left.
        var place = LabelPlacer.Place(Round(500, 400), Size, Monitor, [Monitor, new(450, 0, 550, 800)]);
        Assert.True(place.Right <= 450, $"{place}");
    }

    [Fact]
    public void Always_fully_on_the_monitor()
    {
        var monitor = new RectD(-1920, -300, 1920, 1200);
        var random = new Random(11);
        for (var i = 0; i < 200; i++)
        {
            Pt At() => new(monitor.X - 100 + (random.NextDouble() * (monitor.Width + 200)), monitor.Y - 100 + (random.NextDouble() * (monitor.Height + 200)));
            ScriptCommand shape = (i % 6) switch
            {
                0 => new Circle(At(), random.Next(1, 1500), random.Next(1, 900), "a", null),
                1 => new Box(new(At().X, At().Y, random.Next(1, 1900), random.Next(1, 1100)), false, "a", null),
                2 => new Polyline(PolylineKind.Arrow, [At(), At(), At()], false, "a"),
                3 => new WrittenText("a", At()),
                4 => new PointedLabel("a", At(), null),
                _ => new PointedLabel("a", At(), At()),
            };
            RectD[] taken = [.. Enumerable.Range(0, random.Next(6)).Select(_ => new RectD(At().X, At().Y, random.Next(500), random.Next(500)))];
            var size = new Vector2(random.Next(10, 900), random.Next(20, 200));
            var place = LabelPlacer.Place(shape, size, monitor, taken);
            Assert.Equal((size.X, size.Y), ((float)place.Width, (float)place.Height));
            Assert.True(place.X >= monitor.X && place.Y >= monitor.Y && place.Right <= monitor.Right && place.Bottom <= monitor.Bottom, $"{shape} {size} -> {place}");
        }
    }

    [Fact]
    public void A_label_larger_than_the_monitor_starts_on_it() =>
        Assert.Equal(new Pt(0, 0), LabelPlacer.Place(Round(500, 400), new(1200, 900), Monitor, []) is var p ? new Pt(p.X, p.Y) : default);

    [Fact]
    public void The_AIs_place_is_kept_when_it_is_good()
    {
        var label = new PointedLabel("Nucleus", new(300, 200), new(500, 400));
        Assert.Equal(new RectD(300, 200, 80, 30), LabelPlacer.Place(label, Size, Monitor, []));

        // A corner of another drawing over a tenth of it does no harm.
        Assert.Equal(new RectD(300, 200, 80, 30), LabelPlacer.Place(label, Size, Monitor, [new(364, 215, 100, 100)]));
    }

    [Fact]
    public void The_AIs_place_is_left_when_something_is_there()
    {
        var label = new PointedLabel("Nucleus", new(300, 200), new(500, 400));
        RectD other = new(310, 190, 100, 50);
        var place = LabelPlacer.Place(label, Size, Monitor, [other]);
        Assert.Equal(0, place.Intersect(other).Width);

        // It stays in the area the AI chose rather than going to what it points at.
        Assert.InRange(Math.Abs(place.X - 300) + Math.Abs(place.Y - 200), 1, 150);
    }

    [Fact]
    public void Written_text_is_only_moved_onto_the_monitor()
    {
        Assert.Equal(new RectD(300, 200, 80, 30), LabelPlacer.Place(new WrittenText("a", new(300, 200)), Size, Monitor, [new(300, 200, 80, 30)]));
        Assert.Equal(new RectD(920, 770, 80, 30), LabelPlacer.Place(new WrittenText("a", new(990, 795)), Size, Monitor, []));
    }

    [Fact]
    public void An_arrow_is_named_where_it_begins_and_beside_its_line()
    {
        // It goes up from where it begins, so the place above is on its own line.
        var place = LabelPlacer.Place(new Polyline(PolylineKind.Arrow, [new(500, 700), new(500, 100)], false, "a"), Size, Monitor, []);
        Assert.Equal(new RectD(460, 706, 80, 30), place);
    }

    private static Circle Round(double x, double y) => new(new(x, y), 50, 50, "a", null);
}
