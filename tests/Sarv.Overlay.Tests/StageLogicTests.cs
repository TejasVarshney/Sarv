using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;
using Sarv.Fakes;

namespace Sarv.Overlay.Tests;

/// <summary>Where each drawing is and how clear, for everything that can happen to its window and page.</summary>
public class StageLogicTests
{
    private const long Browser = 1, Editor = 2;
    private static readonly MonitorInfo Left = new(@"\\.\DISPLAY1", new(0, 0, 2000, 1000), 1, true);
    private static readonly MonitorInfo Right = new(@"\\.\DISPLAY2", new(2000, 0, 3000, 1500), 1.5, false);
    private static readonly RectD BrowserThen = new(100, 100, 800, 600);
    private static readonly RectD Spot = new(250, 250, 100, 100);

    private readonly FakeWindowTracker _windows = new();
    private IReadOnlyList<MonitorInfo> _monitors = [Left, Right];

    public StageLogicTests() => _windows.Set(new WindowPlace(Browser, BrowserThen, false));

    [Fact]
    public void A_drawing_belongs_to_the_window_that_was_under_its_centre_in_the_picture()
    {
        var picture = Picture(new(Editor, new(0, 0, 280, 280), false), new(3, new(0, 0, 2000, 1000), true), new(Browser, BrowserThen, false));
        Assert.Equal(Browser, StageLogic.HomeOf(picture, Centre(Spot)).WindowId);
        Assert.Equal(Editor, StageLogic.HomeOf(picture, new(250, 250)).WindowId);
        Assert.Equal(BrowserThen, StageLogic.HomeOf(picture, Centre(Spot)).Then);
    }

    [Fact]
    public void A_drawing_on_the_desktop_belongs_to_no_window_and_stays()
    {
        var home = StageLogic.HomeOf(Picture(new WindowPlace(Browser, BrowserThen, false)), new(1525, 825));
        Assert.Null(home.WindowId);
        _windows.Set(new WindowPlace(Browser, new(300, 0, 800, 600), false));
        Assert.Equal(new Placement(1, default, DrawnState.Visible), Locate(home, new(1500, 800, 50, 50)));
    }

    /// <summary>Otherwise it would mark something in the window that came over it.</summary>
    [Fact]
    public void A_drawing_on_the_desktop_hides_under_a_window()
    {
        var home = StageLogic.HomeOf(Picture(), Centre(Spot));
        Assert.Equal(DrawnState.WindowHidden, Locate(home, Spot).State);
        _windows.Set(new WindowPlace(Browser, BrowserThen, true));
        Assert.Equal(DrawnState.Visible, Locate(home, Spot).State);
    }

    [Fact]
    public void It_is_where_the_window_is_now()
    {
        _windows.Set(new WindowPlace(Browser, new(150, 80, 800, 600), false));
        Assert.Equal(new Placement(1, new(50, -20), DrawnState.Visible), Locate());
    }

    [Fact]
    public void A_window_on_a_monitor_with_another_scale_takes_its_drawings_along_and_they_grow_with_it()
    {
        _windows.Set(new WindowPlace(Browser, new(2100, 100, 1200, 900), false));
        var place = Locate();
        Assert.Equal((1.5, DrawnState.Visible), (place.Scale, place.State));

        // 200 px from the window's corner became 300.
        var circle = Assert.IsType<Circle>(place.Map(new Circle(new(300, 300), 50, 40, "a", null)));
        Assert.Equal((new Pt(2400, 400), 75.0, 60.0), (circle.Center, circle.Rx, circle.Ry));
        Assert.Equal(new RectD(2325, 325, 150, 150), place.Map(Spot));
        Assert.Equal(new Pt(300, 300), place.Back(new Pt(2400, 400)));
    }

    [Fact]
    public void Every_screen_command_can_be_moved_and_scaled()
    {
        var place = new Placement(2, new(10, 20), DrawnState.Visible);
        Assert.Equal(new Box(new(12, 24, 6, 8), true, "a", null), place.Map(new Box(new(1, 2, 3, 4), true, "a", null)));
        Assert.Equal(new Underline(new(12, 24), new(16, 28), null), place.Map(new Underline(new(1, 2), new(3, 4), null)));
        Assert.Equal([new(12, 24), new(16, 28)], ((Polyline)place.Map(new Polyline(PolylineKind.Line, [new(1, 2), new(3, 4)], false, null))).Points);
        Assert.Equal(new WrittenText("a", new(12, 24)), place.Map(new WrittenText("a", new(1, 2))));
        Assert.Equal(new PointedLabel("a", new(12, 24), new(16, 28)), place.Map(new PointedLabel("a", new(1, 2), new(3, 4))));
        Assert.Equal(new PointedLabel("a", new(12, 24), null), place.Map(new PointedLabel("a", new(1, 2), null)));
    }

    [Fact]
    public void A_closed_window_hides_it_for_good()
    {
        _windows.Set();
        Assert.Equal(DrawnState.WindowClosed, Locate().State);
    }

    [Fact]
    public void A_minimised_window_hides_it_where_it_was()
    {
        var before = new Placement(1, new(5, 5), DrawnState.Visible);
        _windows.Set(new WindowPlace(Browser, new(-32000, -32000, 100, 20), true));
        Assert.Equal(before with { State = DrawnState.WindowHidden }, Locate(before: before));
        _windows.Set(new WindowPlace(Browser, BrowserThen, false));
        Assert.Equal(DrawnState.Visible, Locate(before: before with { State = DrawnState.WindowHidden }).State);
    }

    [Theory]
    [InlineData(45, DrawnState.Visible, DrawnState.Visible)]
    [InlineData(55, DrawnState.Visible, DrawnState.WindowHidden)]
    [InlineData(45, DrawnState.WindowHidden, DrawnState.WindowHidden)] // 55% is visible, but 60% is needed to come back
    [InlineData(35, DrawnState.WindowHidden, DrawnState.Visible)]
    public void A_covered_drawing_hides_and_comes_back_a_little_later(int covered, DrawnState before, DrawnState expected)
    {
        _windows.Set(new(Editor, new(200, 200, 50 + covered, 400), false), new(Browser, BrowserThen, false));
        Assert.Equal(expected, Locate(before: new(1, default, before)).State);
    }

    [Fact]
    public void A_spot_that_scrolled_moves_with_the_page()
    {
        _windows.Set(new WindowPlace(Browser, new(110, 100, 800, 600), false));
        Assert.Equal(new Placement(1, new(10, -120), DrawnState.Visible), Locate(follow: new(new(0, -120), FollowState.Following)));
    }

    [Fact]
    public void A_scrolled_page_on_another_scale_moves_it_by_as_much_more()
    {
        _windows.Set(new WindowPlace(Browser, new(2100, 100, 1200, 900), false));
        Assert.Equal(new Pt(2400, 400 - 90), Locate(follow: new(new(0, -60), FollowState.Following)).Map(new Pt(300, 300)));
    }

    [Theory]
    [InlineData(FollowState.OffScreen, 0, DrawnState.Visible)]
    [InlineData(FollowState.Following, -400, DrawnState.ScrolledAway)] // above the window's edge, though still in the followed area
    [InlineData(FollowState.Lost, 0, DrawnState.Faint)]
    public void A_spot_out_of_sight_or_lost(FollowState state, int offset, DrawnState expected) =>
        Assert.Equal(expected, Locate(follow: new(new(0, offset), state)).State);

    [Fact]
    public void A_smaller_window_that_no_longer_shows_the_spot_hides_it()
    {
        _windows.Set(new WindowPlace(Browser, BrowserThen with { Height = 100 }, false));
        Assert.Equal(DrawnState.ScrolledAway, Locate().State);
    }

    [Fact]
    public void An_unplugged_monitor_hides_what_is_on_its_desktop()
    {
        var picture = Picture();
        var home = StageLogic.HomeOf(picture with { Monitor = Right }, new(2525, 125));
        _monitors = [Left];
        Assert.Equal(DrawnState.WindowHidden, Locate(home, new(2500, 100, 50, 50)).State);

        // It came back on the other side.
        _monitors = [Left, Right with { Bounds = new(-3000, 0, 3000, 1500) }];
        Assert.Equal(new Placement(1, new(-5000, 0), DrawnState.Visible), Locate(home, new(2500, 100, 50, 50)));
    }

    [Theory]
    [InlineData(DrawnState.Visible, 1)]
    [InlineData(DrawnState.Faint, 0.25)]
    [InlineData(DrawnState.ScrolledAway, 0)]
    [InlineData(DrawnState.WindowHidden, 0)]
    [InlineData(DrawnState.WindowClosed, 0)]
    public void Each_state_has_its_opacity(DrawnState state, double opacity) => Assert.Equal(opacity, StageLogic.Opacity(state));

    [Fact]
    public void Turning_faint_takes_200_ms_and_everything_else_120()
    {
        var start = TimeSpan.FromSeconds(5);
        var fade = Fade.At(1);
        Assert.False(fade.IsRunning(start));
        var faint = fade.To(DrawnState.Faint, start);
        Assert.Equal(1, faint.Opacity(start));
        Assert.InRange(faint.Opacity(start + Ms(100)), 0.3, 0.95);
        Assert.True(faint.IsRunning(start + Ms(199)));
        Assert.Equal((0.25, false), (faint.Opacity(start + Ms(200)), faint.IsRunning(start + Ms(200))));

        var gone = fade.To(DrawnState.WindowHidden, start);
        Assert.InRange(gone.Opacity(start + Ms(60)), 0.05, 0.95);
        Assert.Equal((0, false), (gone.Opacity(start + Ms(120)), gone.IsRunning(start + Ms(120))));
    }

    /// <summary>A window dragged past quickly must not make the drawing jump.</summary>
    [Fact]
    public void A_fade_that_turns_round_goes_on_from_where_it_is()
    {
        var start = TimeSpan.FromSeconds(5);
        var half = Fade.At(1).To(DrawnState.WindowHidden, start);
        var there = half.Opacity(start + Ms(60));
        Assert.Equal(there, half.To(DrawnState.Visible, start + Ms(60)).Opacity(start + Ms(60)), 0.001);
        Assert.Same(half, half.To(DrawnState.WindowClosed, start + Ms(60)));
    }

    private Placement Locate(Home? home = null, RectD? spot = null, Follow? follow = null, Placement? before = null) =>
        StageLogic.Locate(
            home ?? new Home(Browser, BrowserThen, Left), spot ?? Spot, _windows, _monitors, follow,
            before ?? new(1, default, DrawnState.Visible));

    private static ScreenPicture Picture(params WindowPlace[] windows) => FakeScreenReader.PictureOf(Left) with { Windows = windows };

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    private static Pt Centre(RectD spot) => new(spot.X + (spot.Width / 2), spot.Y + (spot.Height / 2));
}
