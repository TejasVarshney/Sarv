using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Fakes;

namespace Sarv.Board.Tests;

public class BoardViewTests
{
    private static readonly SizeD Page = new(1536, 960);
    private static readonly RectD Below = new(64, 1200, 560, 200);
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(1);

    private readonly ManualTime _time = new();
    private readonly BoardView _view;

    public BoardViewTests()
    {
        _view = new(_time);
        _view.StartAt(Page);
    }

    [Fact]
    public void At_first_the_window_shows_the_page()
    {
        Assert.Equal(new Pt(-120, 0), _view.ToBoard(default));
        Assert.Equal(new Pt(1416, 960), _view.ToBoard(new(1536, 960)));
    }

    [Theory]
    [InlineData(2560)]
    [InlineData(1920)]
    [InlineData(1536)]
    [InlineData(800)]
    [InlineData(600)]
    public void The_columns_are_in_the_middle(double width)
    {
        var page = new SizeD(width, 960);
        _view.StartAt(page);
        InTheMiddle(page, width);

        // Also in the last column and on the next page.
        var last = BoardLayout.Margin + BoardLayout.ColumnsWidth(page) - BoardLayout.Column;
        foreach (var block in new RectD[] { new(last, 300, 560, 100), new(64, 1200, 560, 100), new(last, 1300, 560, 100) })
        {
            _view.Follow(block);
            _time.Advance(Soon);
            InTheMiddle(page, width);
        }

        foreach (var by in new[] { 0.8, 0.7, 0.1 })
        {
            _view.Zoom(by, new(width - 10, 300));
            InTheMiddle(page, width);
        }
    }

    [Fact]
    public void In_another_window_the_columns_stay_in_the_middle()
    {
        _view.Resize(new(768, 480));
        InTheMiddle(Page, 768);

        // So wide that the board cannot become as wide.
        _view.Resize(new(6000, 3000));
        InTheMiddle(Page, 6000);
    }

    [Fact]
    public void Of_a_column_wider_than_the_window_the_beginning_is_shown()
    {
        _view.StartAt(new(400, 960));
        Assert.Equal(0, _view.ToWindow(new(64, 0)).X, 0.01);
    }

    [Fact]
    public void The_next_answer_brings_the_columns_back_to_the_middle()
    {
        _view.Pan(150, 0);
        _view.FollowAgain();
        _view.Follow(new(64, 300, 560, 100));
        _time.Advance(Soon);
        InTheMiddle(Page, 1536);
    }

    [Fact]
    public void Leaves_the_middle_only_for_a_block_that_would_not_be_in_sight()
    {
        // Where a student can put one.
        _view.Follow(new(1300, 300, 560, 100));
        _time.Advance(Soon);
        Assert.Equal(1536 - 64, _view.ToWindow(new(1860, 0)).X, 0.01);
        _view.Follow(new(672, 300, 560, 100));
        _time.Advance(Soon);
        InTheMiddle(Page, 1536);
    }

    [Fact]
    public void In_a_closer_view_it_moves_sideways_only_as_far_as_needed()
    {
        _view.Zoom(2, default);
        _view.Pan(-100, 0);
        var before = _view.ToBoard(default);
        _view.FollowAgain();
        _view.Follow(new(64, 100, 560, 100));
        _time.Advance(Soon);
        Assert.Equal(before.X, _view.ToBoard(default).X, 0.01);
    }

    [Fact]
    public void Follows_the_writing()
    {
        _view.Follow(Below);
        _time.Advance(Soon);
        Assert.Equal(960 - 64, _view.ToWindow(new(64, Below.Bottom)).Y, 0.01);
        Assert.Equal(960 - 64 - 200, _view.ToWindow(new(64, Below.Y)).Y, 0.01);
        Assert.Equal(184, _view.ToWindow(new(64, Below.Y)).X, 0.01);
    }

    [Fact]
    public void Follows_back_to_the_top_of_the_next_column()
    {
        _view.Follow(new(64, 1700, 560, 156));
        _time.Advance(Soon);
        _view.Follow(new(672, 960 + 64, 560, 100));
        _time.Advance(Soon);
        Assert.Equal(new Pt(-120, 960), _view.ToBoard(default));
    }

    [Fact]
    public void What_can_be_seen_already_moves_nothing()
    {
        _view.Follow(new(64, 64, 560, 832));
        Assert.Equal(new Pt(-120, 0), _view.ToBoard(default));
        Assert.False(_view.IsMoving);
    }

    [Fact]
    public void Shows_the_whole_page_of_the_block_when_it_has_room()
    {
        var page = new RectD(64, 960 + 64, 560, 960 - 128);
        _view.Follow(new(64, 960 + 64, 560, 40), page);
        _time.Advance(Soon);
        Assert.Equal(new Pt(-120, 960), _view.ToBoard(default));

        // In a closer view the block alone counts.
        _view.Zoom(2, default);
        _view.FollowAgain();
        _view.Follow(new(64, 1700, 560, 40), page);
        _time.Advance(Soon);
        Assert.Equal(480 - 64, _view.ToWindow(new(64, 1740)).Y / 2, 0.01);
    }

    [Fact]
    public void Of_a_block_larger_than_the_window_its_beginning_is_shown()
    {
        _view.Zoom(3, default);
        _view.FollowAgain();
        _view.Follow(new(672, 1200, 560, 800));
        _time.Advance(Soon);
        var at = _view.ToBoard(default);
        Assert.Equal(672, at.X, 0.01);
        Assert.Equal(1200, at.Y, 0.01);
    }

    [Fact]
    public void Glides_to_the_writing_and_without_motion_is_there_at_once()
    {
        _view.Follow(Below);
        Assert.Equal(0, _view.ToBoard(default).Y);
        Assert.True(_view.IsMoving);
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.InRange(_view.ToBoard(default).Y, 1, 503);

        _view.StartAt(Page);
        _view.HasMotion = false;
        _view.Follow(Below);
        Assert.Equal(504, _view.ToBoard(default).Y, 0.01);
        Assert.False(_view.IsMoving);
    }

    [Fact]
    public void Does_not_follow_while_the_student_looks_elsewhere()
    {
        _view.Pan(0, -100);
        var before = _view.ToBoard(default);
        Assert.Equal(new Pt(-120, 100), before);
        _view.Follow(Below);
        _time.Advance(Soon);
        Assert.Equal(before, _view.ToBoard(default));

        // The next answer begins.
        _view.FollowAgain();
        _view.Follow(Below);
        _time.Advance(Soon);
        Assert.Equal(504, _view.ToBoard(default).Y, 0.01);
    }

    [Fact]
    public void Panning_goes_on_from_what_is_seen_now()
    {
        _view.Follow(Below);
        _time.Advance(TimeSpan.FromMilliseconds(60));
        var seen = _view.ToBoard(default);
        _view.Pan(0, 10);
        Assert.Equal(seen.Y - 10, _view.ToBoard(default).Y, 0.01);
        _time.Advance(Soon);
        Assert.Equal(seen.Y - 10, _view.ToBoard(default).Y, 0.01);
    }

    [Theory]
    [InlineData(1.7)]
    [InlineData(0.6)]
    [InlineData(100)]
    public void Zoom_keeps_the_place_under_the_pointer(double by)
    {
        _view.Pan(-333, -777);
        var pointer = new Pt(900, 321);
        var before = _view.ToBoard(pointer);
        _view.Zoom(by, pointer);
        var after = _view.ToBoard(pointer);
        Assert.Equal(before.Y, after.Y, 0.01);
        if (by > 1)
        {
            Assert.Equal(before.X, after.X, 0.01);
        }
        else
        {
            // All columns have room, and are in the middle then.
            InTheMiddle(Page, 1536);
        }

        Assert.NotEqual(new Pt(0, 0), _view.ToBoard(default));
    }

    /// <summary>As after looking at it from far away, and dragging it to the side.</summary>
    [Fact]
    public void Only_zooming_out_pulls_a_dragged_board_to_the_middle()
    {
        _view.Zoom(0.5, default);
        _view.Pan(250, 0);
        var pointer = new Pt(900, 321);
        var before = _view.ToBoard(pointer);
        _view.Zoom(1.2, pointer);
        Assert.Equal(before.X, _view.ToBoard(pointer).X, 0.01);
        Assert.Equal(before.Y, _view.ToBoard(pointer).Y, 0.01);
        _view.Zoom(0.9, pointer);
        InTheMiddle(Page, 1536);
    }

    [Fact]
    public void While_it_is_held_nothing_but_the_student_moves_it()
    {
        _view.Follow(Below);
        _time.Advance(TimeSpan.FromMilliseconds(100));
        _view.IsHeld = true;
        var seen = _view.ToBoard(default);
        _time.Advance(Soon);
        Assert.Equal(seen, _view.ToBoard(default));
        _view.FollowAgain();
        _view.Follow(Below);
        _time.Advance(Soon);
        Assert.Equal(seen, _view.ToBoard(default));
        _view.Pan(0, -10);
        Assert.Equal(seen.Y + 10, _view.ToBoard(default).Y, 0.01);

        // The next block is followed again.
        _view.FollowAgain();
        _view.IsHeld = false;
        _view.Follow(Below);
        _time.Advance(Soon);
        Assert.Equal(504, _view.ToBoard(default).Y, 0.01);
    }

    [Fact]
    public void Who_works_at_one_place_looks_there_until_the_next_answer()
    {
        _view.IsHeld = true;
        _view.IsHeld = false;
        _view.Follow(Below);
        Assert.False(_view.IsMoving);
    }

    [Fact]
    public void Goes_to_a_block_also_while_the_student_looks_elsewhere()
    {
        _view.Pan(0, -10);
        _view.GoTo(Below);
        _time.Advance(Soon);
        Assert.InRange(_view.ToWindow(new(64, Below.Y)).Y, 0, 760);
    }

    [Fact]
    public void Zoom_stays_between_its_limits()
    {
        double Zoom() => _view.ToWindow(new(1, 0)).X - _view.ToWindow(default).X;
        _view.Zoom(1000, default);
        Assert.Equal(3, Zoom(), 0.001);
        _view.Zoom(0.0001, default);
        Assert.Equal(0.4, Zoom(), 0.001);
    }

    [Fact]
    public void Another_window_shows_the_same_width_of_the_board()
    {
        _view.Pan(0, -500);
        _view.Resize(new(768, 480));
        Assert.Equal(new Pt(-120, 500), _view.ToBoard(default));
        Assert.Equal(1416, _view.ToBoard(new(768, 0)).X, 0.01);
    }

    [Fact]
    public void Finds_the_block_on_top()
    {
        _view.Blocks = [("b1", new(0, 0, 100, 100)), ("b2", new(50, 50, 100, 100))];
        Assert.Equal("b1", _view.BlockAt(new(10, 10)));
        Assert.Equal("b2", _view.BlockAt(new(75, 75)));
        Assert.Null(_view.BlockAt(new(300, 10)));
    }

    private void InTheMiddle(SizeD page, double window)
    {
        var left = _view.ToWindow(new(BoardLayout.Margin, 0)).X;
        var right = window - _view.ToWindow(new(BoardLayout.Margin + BoardLayout.ColumnsWidth(page), 0)).X;
        Assert.Equal(left, right, 0.01);
        Assert.True(left >= 0);
    }
}
