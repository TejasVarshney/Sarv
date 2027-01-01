using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Fakes;
using Windows.System;

namespace Sarv.Board.Tests;

public class BoardToolsTests
{
    private static readonly SizeD Page = new(1536, 960);
    private static readonly Pt Empty = new(1000, 700);

    private readonly ManualTime _time = new();
    private readonly Blackboard _board = new(new(Guid.NewGuid(), "", DateTimeOffset.UnixEpoch, Page, [], [], []));
    private readonly BoardView _view;
    private readonly BoardTools _tools;
    private int _changes;

    public BoardToolsTests()
    {
        _view = new(_time);
        _view.StartAt(Page);
        _tools = new(_board, _view);
        _board.Changed += () =>
        {
            _changes++;
            Place();
        };
    }

    private BoardBlock Only => Assert.Single(_board.State.Blocks);

    [Fact]
    public void The_wheel_scrolls()
    {
        var before = _view.ToBoard(Empty);
        _tools.Wheel(Empty, -1);
        var after = _view.ToBoard(Empty);
        Assert.Equal(before.X, after.X);
        Assert.InRange(after.Y - before.Y, 50, 200);
        _tools.Wheel(Empty, 1);
        Assert.Equal(before, _view.ToBoard(Empty));
        _tools.Wheel(Empty, -1, sideways: true);
        Assert.InRange(_view.ToBoard(Empty).X - before.X, 50, 200);
    }

    [Fact]
    public void Ctrl_and_the_wheel_zoom_round_the_pointer()
    {
        var before = _view.ToBoard(Empty);
        _tools.Wheel(Empty, 2, zooms: true);
        Near(before, _view.ToBoard(Empty));
        Assert.InRange(Zoom, 1.1, 1.6);
        _tools.Wheel(Empty, -2, zooms: true);
        Assert.Equal(1, Zoom, 0.001);
    }

    [Fact]
    public void Dragging_the_empty_board_pans()
    {
        var before = _view.ToBoard(Empty);
        Drag(Empty, new(950, 640));
        Near(before, _view.ToBoard(new(950, 640)));
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void A_block_dragged_by_more_than_4_px_moves_and_stays_there()
    {
        Add(Note("one"));
        var (from, steps) = (On("b1"), _changes);
        _tools.Down(from);
        _tools.Move(new(from.X + 3, from.Y));
        Assert.Null(_tools.Hand.Moving);
        _tools.Move(new(from.X + 200, from.Y + 90));
        Assert.Equal(("b1", new Pt(264, 154)), _tools.Hand.Moving);
        Assert.Equal(steps, _changes);
        _tools.Up(new(from.X + 210, from.Y + 90));
        Assert.Equal(new Pt(274, 154), Only.PinnedAt);
        Assert.Null(_tools.Hand.Moving);
        Assert.Equal(steps + 1, _changes);
        Assert.Equal("b1", _tools.Chosen);

        // Less is only a click.
        from = On("b1");
        Drag(from, new(from.X + 3, from.Y + 2));
        Assert.Equal(new Pt(274, 154), Only.PinnedAt);
        Assert.Equal(steps + 1, _changes);
    }

    [Fact]
    public void In_a_closer_view_a_block_still_goes_with_the_pointer()
    {
        Add(Note("one"));
        _view.Zoom(2, On("b1"));
        var from = On("b1");
        _tools.Down(from);
        _tools.Move(new(from.X + 100, from.Y));
        Assert.Equal(new Pt(114, 64), _tools.Hand.Moving?.At);

        // Also when the board goes on below it.
        _tools.Wheel(new(from.X + 100, from.Y), -1);
        Assert.True(_tools.Hand.Moving?.At.Y > 100);
    }

    public static TheoryData<ScriptCommand, string, string, ScriptCommand> Texts => new()
    {
        { Note("one"), "one", "two", Note("two") },
        { new BoardText(BoardTextKind.Fact, "one"), "one", " दो ", new BoardText(BoardTextKind.Fact, "दो") },
        { new BoardText(BoardTextKind.Heading, "one"), "one", "two\rlines\r\r", new BoardText(BoardTextKind.Heading, "two\nlines") },
        { new Definition("Cell", "A room"), "Cell\nA room", "Cells\rSmall\rrooms", new Definition("Cells", "Small rooms") },
        { new Definition("Cell", "A room"), "Cell\nA room", "Cells", new Definition("Cells", "A room") },
    };

    [Theory]
    [MemberData(nameof(Texts))]
    public void A_double_click_opens_a_text_box_there(ScriptCommand content, string shown, string typed, ScriptCommand becomes)
    {
        Add(content);
        DoubleClick(On("b1"));
        var text = _tools.Text!;
        Assert.Equal((shown, "b1"), (text.Typed, text.Block));
        Assert.InRange(text.At.X, 64, 100);
        Assert.InRange(text.At.Y, 64, 84);

        text.Typed = typed;
        _tools.KeepText();
        Assert.Null(_tools.Text);
        Assert.Equal((becomes, Writer.Student, "b1"), (Only.Content, Only.By, Only.Id));
        Assert.Null(Only.PinnedAt);
    }

    [Fact]
    public void Each_line_of_steps_is_one_of_them()
    {
        Add(new Steps(["Take a\nleaf", "Look"]));
        DoubleClick(On("b1"));
        Assert.Equal("Take a leaf\nLook", _tools.Text!.Typed);
        _tools.Text.Typed = "Take a leaf\r\r Cut it \rLook";
        _tools.KeepText();
        Assert.Equal(["Take a leaf", "Cut it", "Look"], Assert.IsType<Steps>(Only.Content).Items);
    }

    [Fact]
    public void What_is_more_than_words_is_not_typed_over_but_can_be_moved()
    {
        Add(new Formula("a", null));
        DoubleClick(On("b1"));
        Assert.Null(_tools.Text);
        Assert.Single(_board.State.Blocks);
        var from = On("b1");
        Drag(from, new(from.X + 50, from.Y));
        Assert.Equal(new Pt(114, 64), Only.PinnedAt);
    }

    [Fact]
    public void A_click_beside_keeps_what_was_typed()
    {
        Add(Note("one"));
        DoubleClick(On("b1"));
        _tools.Text!.Typed = "two";
        Click(Empty);
        Assert.Equal(Note("two"), Only.Content);
        Assert.Null(_tools.Text);
        Assert.Null(_tools.Chosen);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \r ")]
    [InlineData("\u200B")]
    [InlineData("one")]
    public void Nothing_or_the_same_leaves_it_as_it_was(string typed)
    {
        Add(Note("one"));
        var changes = _changes;
        DoubleClick(On("b1"));
        _tools.Text!.Typed = typed;
        _tools.KeepText();
        Assert.Equal((Note("one"), Writer.Teacher, changes), (Only.Content, Only.By, _changes));
    }

    [Fact]
    public void Leaving_it_keeps_the_old_text()
    {
        Add(Note("one"));
        DoubleClick(On("b1"));
        _tools.Text!.Typed = "two";
        _tools.LeaveText();
        Assert.Equal((Note("one"), null), (Only.Content, _tools.Text));
    }

    [Fact]
    public void A_double_click_on_the_empty_board_begins_a_note_of_their_own()
    {
        DoubleClick(Empty);
        var at = _tools.Text!.At;
        Assert.Equal(_view.ToBoard(Empty).X, at.X, 0.01);
        Assert.InRange(_view.ToBoard(Empty).Y - at.Y, 5, 30);
        _tools.Text.Typed = "Mine";
        _tools.KeepText();
        Assert.Equal((Note("Mine"), Writer.Student), (Only.Content, Only.By));
        Assert.InRange(at.X - Only.PinnedAt!.Value.X, 20, 40);
        Assert.Equal(at.Y, Only.PinnedAt.Value.Y, 0.01);
        _tools.Undo();
        Assert.Empty(_board.State.Blocks);
    }

    [Fact]
    public void An_empty_text_box_is_no_note()
    {
        DoubleClick(Empty);
        _tools.Text!.Typed = "  ";
        _tools.KeepText();
        Assert.Empty(_board.State.Blocks);
        Assert.False(_tools.CanUndo);
    }

    [Fact]
    public void The_title_follows_a_heading_that_the_student_writes_anew()
    {
        Add(new BoardText(BoardTextKind.Heading, "Cels"));
        DoubleClick(On("b1"));
        _tools.Text!.Typed = "Cells";
        _tools.KeepText();
        Assert.Equal("Cells", _board.State.Title);
    }

    [Fact]
    public void Delete_takes_the_chosen_block_and_Ctrl_Z_brings_it_back()
    {
        Add(Note("one"));
        Add(Note("two"));
        Assert.False(_tools.Key(VirtualKey.Delete));
        Click(On("b1"));
        Assert.True(_tools.Key(VirtualKey.Delete));
        Assert.Equal(["b2"], _board.State.Blocks.Select(b => b.Id));
        Assert.Null(_tools.Chosen);
        Assert.True(_tools.Key(VirtualKey.Z, VirtualKeyModifiers.Control));
        Assert.Equal(["b1", "b2"], _board.State.Blocks.Select(b => b.Id));
    }

    [Fact]
    public void The_pen_draws_on_the_block_under_its_first_point()
    {
        Add(Note("one"));
        Add(Note("two"));
        Assert.True(_tools.Key(VirtualKey.P));
        Assert.Equal(BoardTool.Pen, _tools.Tool);
        var changes = _changes;
        Draw(On("b1"), Empty, through: On("b2"));
        Assert.Equal(changes + 1, _changes);
        var stroke = Assert.Single(_board.State.Blocks[0].Strokes);
        Assert.Empty(_board.State.Blocks[1].Strokes);

        // From the corner of the block, and to the very end.
        Assert.Equal(new Pt(10, 10), stroke.Points[0]);
        var end = _view.ToBoard(Empty);
        Near(new(end.X - 64, end.Y - 64), stroke.Points[^1]);
        Assert.Null(stroke.Pressures);
        Assert.True(_tools.Key(VirtualKey.P));
        Assert.Equal(BoardTool.Select, _tools.Tool);
    }

    [Fact]
    public void A_pen_that_can_tell_draws_with_pressure()
    {
        _tools.Tool = BoardTool.Pen;
        _tools.Down(Empty, PointerKind.Pen, 7, 0.2);
        _tools.Move(new(1040, 700), PointerKind.Pen, 7, 0.9);
        _tools.Up(new(1080, 700), 7);
        var stroke = Assert.Single(_board.State.Strokes);
        Assert.Equal(stroke.Points.Count, stroke.Pressures!.Count);
        Assert.Equal(0.2, stroke.Pressures[0], 0.001);
        Assert.InRange(stroke.Pressures[1], 0.4, 0.9);
    }

    [Fact]
    public void A_click_with_the_pen_is_a_dot()
    {
        _tools.Tool = BoardTool.Pen;
        Click(Empty);
        Assert.Single(Assert.Single(_board.State.Strokes).Points);
    }

    /// <summary>It has its home on the board itself, and not on any block.</summary>
    [Fact]
    public void A_stroke_beside_the_blocks_stays_at_its_place_on_the_board()
    {
        _tools.Tool = BoardTool.Pen;
        _view.Zoom(2, Empty);
        Draw(Empty, new(1100, 700));
        var stroke = Assert.Single(_board.State.Strokes);
        Near(_view.ToBoard(Empty), stroke.Points[0]);
        _tools.Undo();
        Assert.Empty(_board.State.Strokes);
    }

    [Fact]
    public void Strokes_move_with_their_block()
    {
        Add(Note("one"));
        _tools.Tool = BoardTool.Pen;
        Draw(On("b1"), new(On("b1").X + 60, On("b1").Y));
        var stroke = Only.Strokes[0];
        _tools.Tool = BoardTool.Select;
        Drag(On("b1"), Empty);
        Assert.NotNull(Only.PinnedAt);
        Assert.Same(stroke, Only.Strokes[0]);
    }

    [Fact]
    public void A_stroke_on_a_block_that_went_meanwhile_stays_where_it_was_drawn()
    {
        Add(Note("one"));
        _tools.Tool = BoardTool.Pen;
        var from = On("b1");
        _tools.Down(from);
        _board.Remove("b1");
        _tools.Up(new(from.X + 50, from.Y));
        Near(_view.ToBoard(from), Assert.Single(_board.State.Strokes).Points[0]);
    }

    [Fact]
    public void Typing_while_the_teacher_writes_is_not_disturbed()
    {
        Add(Note("one"));
        DoubleClick(On("b1"));
        var text = _tools.Text!;
        text.Typed = "my own w";
        var place = _view.ToWindow(text.At);

        // The next answer, which goes on far below.
        for (var i = 0; i < 20; i++)
        {
            Add(Note($"{i}"));
        }

        _view.FollowAgain();
        _view.Follow(new(64, 3000, 560, 100));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Same(text, _tools.Text);
        Assert.Equal(("my own w", place), (text.Typed, _view.ToWindow(text.At)));
        _tools.KeepText();
        Assert.Equal(Note("my own w"), _board.State.Blocks[0].Content);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_the_student_types_wins_over_a_change_of_the_AI(bool isRemoved)
    {
        Add(Note("one"));
        DoubleClick(On("b1"));
        _tools.Text!.Typed = "mine";
        if (isRemoved)
        {
            _board.Remove("b1");
        }
        else
        {
            _board.Replace("b1", new Formula("a", null));
        }

        Assert.NotNull(_tools.Text);
        _tools.KeepText();
        Assert.Equal((Note("mine"), Writer.Student), (Only.Content, Only.By));
        Assert.Equal(isRemoved ? new Pt(64, 64) : null, Only.PinnedAt);
    }

    [Fact]
    public void Without_a_word_of_the_student_the_change_of_the_AI_stays()
    {
        Add(Note("one"));
        DoubleClick(On("b1"));
        _board.Replace("b1", Note("shorter"));
        _tools.KeepText();
        Assert.Equal((Note("shorter"), Writer.Teacher), (Only.Content, Only.By));
    }

    [Fact]
    public void Undo_covers_everything_the_student_did()
    {
        Add(Note("one"));
        Drag(On("b1"), new(On("b1").X + 300, On("b1").Y));
        DoubleClick(On("b1"));
        _tools.Text!.Typed = "two";
        _tools.KeepText();
        Click(On("b1"));
        _tools.Key(VirtualKey.Delete);
        _tools.Tool = BoardTool.Pen;
        Draw(Empty, new(1100, 720));

        _tools.Undo();
        Assert.Empty(_board.State.Strokes);
        Assert.Empty(_board.State.Blocks);
        _tools.Undo();
        Assert.Equal(Note("two"), Only.Content);
        _tools.Undo();
        Assert.Equal((Note("one"), Writer.Teacher), (Only.Content, Only.By));
        Assert.NotNull(Only.PinnedAt);
        _tools.Undo();
        Assert.Null(Only.PinnedAt);
    }

    [Fact]
    public void Undo_in_the_middle_of_a_movement_ends_only_that()
    {
        Add(Note("one"));
        _tools.Down(On("b1"));
        _tools.Move(Empty);
        _tools.Undo();
        _tools.Move(new(300, 300));
        _tools.Up(new(300, 300));
        Assert.Null(Only.PinnedAt);

        _tools.Tool = BoardTool.Pen;
        _tools.Down(Empty);
        _tools.Move(new(1100, 700));
        _tools.Undo();
        _tools.Up(new(1100, 700));
        Assert.Empty(_board.State.Strokes);
        Assert.Single(_board.State.Blocks);
    }

    /// <summary>They have a meaning of their own in a text box, and so has every letter.</summary>
    [Fact]
    public void In_a_text_box_keys_are_for_the_text()
    {
        Add(Note("one"));
        DoubleClick(On("b1"));
        foreach (var key in new[] { VirtualKey.P, VirtualKey.Delete, VirtualKey.Left, VirtualKey.Enter, VirtualKey.Tab })
        {
            Assert.False(_tools.Key(key));
        }

        Assert.False(_tools.Key(VirtualKey.Z, VirtualKeyModifiers.Control));
        Assert.Equal((BoardTool.Select, 1), (_tools.Tool, _board.State.Blocks.Count));
        Assert.NotNull(_tools.Text);
    }

    /// <summary>Ctrl and Alt are for talking.</summary>
    [Theory]
    [InlineData(VirtualKeyModifiers.Control | VirtualKeyModifiers.Menu)]
    [InlineData(VirtualKeyModifiers.Windows)]
    [InlineData(VirtualKeyModifiers.Menu)]
    public void Other_shortcuts_are_left_alone(VirtualKeyModifiers with)
    {
        Add(Note("one"));
        Click(On("b1"));
        Assert.All([VirtualKey.Z, VirtualKey.P, VirtualKey.Delete, VirtualKey.Left], key => Assert.False(_tools.Key(key, with)));
        Assert.Single(_board.State.Blocks);
    }

    [Fact]
    public void Tab_goes_from_block_to_block_and_on_to_the_buttons()
    {
        Add(Note("one"));
        Add(Note("two"));
        Assert.True(_tools.Key(VirtualKey.Tab));
        Assert.Equal("b1", _tools.Chosen);
        Assert.True(_tools.Key(VirtualKey.Tab));
        Assert.Equal("b2", _tools.Chosen);
        Assert.False(_tools.Key(VirtualKey.Tab));
        Assert.Null(_tools.Chosen);
        Assert.True(_tools.Key(VirtualKey.Tab, VirtualKeyModifiers.Shift));
        Assert.Equal("b2", _tools.Chosen);
    }

    [Fact]
    public void A_block_chosen_by_Tab_comes_into_sight()
    {
        for (var i = 0; i < 30; i++)
        {
            Add(Note($"{i}"));
        }

        _view.Pan(0, -500);
        _tools.Key(VirtualKey.Tab, VirtualKeyModifiers.Shift);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.InRange(On(_tools.Chosen!).Y, 0, 900);
    }

    [Fact]
    public void Enter_edits_the_chosen_block_or_begins_a_note()
    {
        Add(Note("one"));
        Click(On("b1"));
        Assert.True(_tools.Key(VirtualKey.Enter));
        Assert.Equal("b1", _tools.Text?.Block);
        _tools.LeaveText();
        Click(Empty);
        Assert.True(_tools.Key(VirtualKey.Enter));
        Assert.Null(_tools.Text!.Block);
        var at = _view.ToWindow(_tools.Text.At);
        Assert.InRange(at.X, 300, 900);
        Assert.InRange(at.Y, 300, 700);
    }

    /// <summary>However long an arrow is held, it is one step.</summary>
    [Fact]
    public void Arrows_move_the_chosen_block_in_one_step()
    {
        Add(Note("one"));
        Click(On("b1"));
        var changes = _changes;
        for (var i = 0; i < 5; i++)
        {
            Assert.True(_tools.Key(VirtualKey.Right));
        }

        _tools.Key(VirtualKey.Down, VirtualKeyModifiers.Shift);
        Assert.Equal(changes, _changes);
        _tools.KeyUp(VirtualKey.Down);
        Assert.Equal(changes + 1, _changes);
        Assert.InRange(Only.PinnedAt!.Value.X, 90, 200);
        Assert.InRange(Only.PinnedAt.Value.Y, 65, 70);
        _tools.Undo();
        Assert.Null(Only.PinnedAt);
    }

    [Fact]
    public void Without_a_chosen_block_arrows_scroll()
    {
        Assert.True(_tools.Key(VirtualKey.Down));
        Assert.True(_view.ToBoard(default).Y > 0);
        Assert.True(_tools.Key(VirtualKey.Up));
        Assert.Equal(0, _view.ToBoard(default).Y, 0.001);
        _tools.Key(VirtualKey.PageDown);
        Assert.InRange(_view.ToBoard(default).Y, 700, 960);
    }

    [Fact]
    public void A_finger_pans_also_over_a_block_and_while_the_pen_is_chosen()
    {
        Add(Note("one"));
        _tools.Tool = BoardTool.Pen;
        var from = On("b1");
        var before = _view.ToBoard(from);
        _tools.Down(from, PointerKind.Finger, 1);
        _tools.Move(new(from.X + 100, from.Y + 100), PointerKind.Finger, 1);
        _tools.Up(new(from.X + 100, from.Y + 100), 1);
        Near(before, _view.ToBoard(new(from.X + 100, from.Y + 100)));
        Assert.Equal((null, 0), (Only.PinnedAt, Only.Strokes.Count));
    }

    [Fact]
    public void A_tap_of_a_finger_chooses()
    {
        Add(Note("one"));
        _tools.Down(On("b1"), PointerKind.Finger, 1);
        _tools.Up(On("b1"), 1);
        Assert.Equal("b1", _tools.Chosen);
    }

    [Fact]
    public void Two_fingers_zoom()
    {
        _tools.Down(new(600, 400), PointerKind.Finger, 1);
        _tools.Down(new(800, 400), PointerKind.Finger, 2);
        var middle = _view.ToBoard(new(700, 400));
        _tools.Move(new(500, 400), PointerKind.Finger, 1);
        _tools.Move(new(900, 400), PointerKind.Finger, 2);
        Assert.Equal(2, Zoom, 0.01);
        Near(middle, _view.ToBoard(new(700, 400)));
        _tools.Up(new(500, 400), 1);
        _tools.Up(new(900, 400), 2);
        Assert.Null(_tools.Chosen);
    }

    [Fact]
    public void A_pen_moves_blocks_while_the_pen_is_not_chosen()
    {
        Add(Note("one"));
        var from = On("b1");
        _tools.Down(from, PointerKind.Pen, 3, 0.5);
        _tools.Move(new(from.X + 100, from.Y), PointerKind.Pen, 3, 0.5);
        _tools.Up(new(from.X + 100, from.Y), 3);
        Assert.Equal(new Pt(164, 64), Only.PinnedAt);
        Assert.Empty(Only.Strokes);
    }

    [Fact]
    public void Ending_keeps_whatever_is_under_way()
    {
        Add(Note("one"));
        _tools.Tool = BoardTool.Pen;
        _tools.Down(On("b1"));
        _tools.Finish();
        Assert.Single(Only.Strokes);

        _tools.Tool = BoardTool.Select;
        _tools.Down(On("b1"));
        _tools.Move(Empty);
        _tools.Finish();
        Assert.NotNull(Only.PinnedAt);

        DoubleClick(On("b1"));
        _tools.Text!.Typed = "two";
        _tools.Finish();
        Assert.Equal(Note("two"), Only.Content);
    }

    [Fact]
    public void A_text_that_grows_over_the_edge_stays_in_sight()
    {
        DoubleClick(new(1500, 300));
        _tools.Uncover(new(1490, 290, 300, 50));
        Assert.InRange(_view.ToWindow(_tools.Text!.At).X, 1100, 1300);
        var place = _view.ToWindow(_tools.Text.At);
        _tools.Uncover(new(place.X, place.Y, 200, 50));
        Assert.Equal(place, _view.ToWindow(_tools.Text.At));
    }

    private double Zoom => _view.ToWindow(new(1, 0)).X - _view.ToWindow(default).X;

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private static void Near(Pt expected, Pt actual)
    {
        Assert.Equal(expected.X, actual.X, 0.02);
        Assert.Equal(expected.Y, actual.Y, 0.02);
    }

    private void Add(ScriptCommand content) => _board.Add(Guid.NewGuid(), Writer.Teacher, content);

    /// <summary>As the drawing thread does, with blocks that are all of one size.</summary>
    private void Place()
    {
        var places = BoardLayout.Place(_board.State.Blocks, _ => new(500, 100), Page);
        _view.Blocks = [.. _board.State.Blocks.Select(b => (b.Id, places[b.Id]))];
    }

    /// <summary>A place in the window that is 10 from the corner of the block.</summary>
    private Pt On(string block)
    {
        var area = _view.Blocks.Single(b => b.Id == block).Area;
        return _view.ToWindow(new(area.X + 10, area.Y + 10));
    }

    private void Click(Pt at)
    {
        _tools.Down(at);
        _tools.Up(at);
    }

    /// <summary>In the order in which Windows tells it.</summary>
    private void DoubleClick(Pt at)
    {
        Click(at);
        _tools.Down(at);
        _tools.DoubleClick(at);
        _tools.Up(at);
    }

    private void Drag(Pt from, Pt to)
    {
        _tools.Down(from);
        _tools.Move(new((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        _tools.Move(to);
        _tools.Up(to);
    }

    private void Draw(Pt from, Pt to, Pt? through = null)
    {
        _tools.Down(from);
        _tools.Move(through ?? to);
        _tools.Move(to);
        _tools.Up(to);
    }
}
