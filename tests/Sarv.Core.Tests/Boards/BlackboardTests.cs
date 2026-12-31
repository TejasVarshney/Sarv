using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Tests.Boards;

public class BlackboardTests
{
    private static readonly Guid Answer = Guid.NewGuid();
    private static readonly PictureData Leaf = new([1, 2, 3], 900, 600, "Name, CC BY 4.0", null);
    private static readonly PenStroke Stroke = new([new(1, 2), new(3, 4)], "#FFFFFF", 3);

    private readonly Blackboard _board = new(new(Guid.NewGuid(), "Cells", DateTimeOffset.UnixEpoch, new(1512, 960), [], [], []));
    private int _changes;

    public BlackboardTests() => _board.Changed += () => _changes++;

    [Fact]
    public void Ids_are_not_used_again_after_remove()
    {
        Assert.Equal("b1", Add("one").Id);
        Assert.Equal("b2", Add("two").Id);
        Assert.True(_board.Remove("b2"));
        Assert.Equal("b3", Add("three").Id);
        Assert.Equal(["b1", "b3"], _board.State.Blocks.Select(b => b.Id));
    }

    [Fact]
    public void Ids_are_not_used_again_after_undo()
    {
        Add("one");
        Assert.True(_board.Undo());
        Assert.Equal("b2", Add("two").Id);
    }

    [Fact]
    public void A_reopened_board_goes_on_after_its_highest_id()
    {
        Add("one");
        Add("two");
        Add("three");
        _board.Remove("b1");
        Assert.Equal("b4", new Blackboard(_board.State).Add(Answer, Writer.Teacher, Note("four")).Id);
    }

    [Fact]
    public void Undo_brings_back_a_changed_block()
    {
        Add("long");
        Assert.True(_board.Replace("b1", Note("short")));
        Assert.Equal(Note("short"), Only.Content);

        Assert.True(_board.Undo());
        Assert.Equal(Note("long"), Only.Content);
        Assert.True(_board.Undo());
        Assert.Empty(_board.State.Blocks);
        Assert.Equal(4, _changes);

        Assert.False(_board.Undo());
        Assert.Equal(4, _changes);
    }

    [Fact]
    public void Each_kind_of_change_is_one_step()
    {
        Add("one");
        _board.Pin("b1", new(5, 6));
        _board.AddStroke(Stroke, "b1");
        _board.AddStroke(Stroke, null);
        _board.Remove("b1");

        _board.Undo();
        Assert.Equal((new Pt(5, 6), 1, 1), (Only.PinnedAt, Only.Strokes.Count, _board.State.Strokes.Count));
        _board.Undo();
        Assert.Equal((1, 0), (Only.Strokes.Count, _board.State.Strokes.Count));
        _board.Undo();
        Assert.Empty(Only.Strokes);
        _board.Undo();
        Assert.Null(Only.PinnedAt);
    }

    [Fact]
    public void Changing_a_block_that_is_not_there_does_nothing()
    {
        Add("one");
        var (before, changes) = (_board.State, _changes);

        Assert.False(_board.Replace("b9", Note("x")));
        Assert.False(_board.SetPicture("b9", Leaf));
        Assert.False(_board.Pin("b9", new(1, 1)));
        Assert.False(_board.Remove("b9"));
        _board.AddStroke(Stroke, "b9");

        Assert.Same(before, _board.State);
        Assert.Equal(changes, _changes);
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
    }

    [Fact]
    public void Changing_a_block_leaves_its_place_and_its_strokes()
    {
        Add("one");
        _board.Pin("b1", new(5, 6));
        _board.AddStroke(Stroke, "b1");
        _board.Replace("b1", Note("two"));
        Assert.Equal((new Pt(5, 6), Answer, Writer.Teacher), (Only.PinnedAt, Only.Answer, Only.By));
        Assert.Equal([Stroke], Only.Strokes);
    }

    [Fact]
    public void A_state_taken_earlier_does_not_change()
    {
        Add("one");
        var before = _board.State;
        Add("two");
        _board.AddTalk(new(true, "Why?"));
        Assert.Single(before.Blocks);
        Assert.Empty(before.Talk);
    }

    [Fact]
    public void A_picture_is_not_a_step_and_undo_does_not_lose_it()
    {
        AddPicture("leaf");
        _board.Pin("b1", new(5, 6));
        Assert.True(_board.SetPicture("b1", Leaf));
        Assert.Equal(3, _changes);

        _board.Undo();
        Assert.Equal((null, Leaf), (Only.PinnedAt, Only.Picture));
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
    }

    [Fact]
    public void A_picture_that_comes_after_its_block_was_removed_is_there_after_undo()
    {
        AddPicture("leaf");
        _board.Remove("b1");
        Assert.False(_board.SetPicture("b1", Leaf));
        Assert.Equal(2, _changes);
        _board.Undo();
        Assert.Equal(Leaf, Only.Picture);
    }

    [Fact]
    public void Another_picture_or_a_note_does_not_keep_the_old_picture()
    {
        AddPicture("leaf");
        _board.SetPicture("b1", Leaf);
        _board.Replace("b1", new Picture("leaf", "Another caption"));
        Assert.Equal(Leaf, Only.Picture);

        _board.Replace("b1", new Picture("root", "A root"));
        Assert.Null(Only.Picture);
        var root = Leaf with { Credit = "Root" };
        _board.SetPicture("b1", root);
        _board.Replace("b1", Note("No picture"));
        Assert.Null(Only.Picture);

        _board.Undo();
        Assert.Equal(root, Only.Picture);
        _board.Undo();
        Assert.Equal(Leaf, Only.Picture);
    }

    [Fact]
    public void Undo_does_not_remove_talk()
    {
        Add("one");
        _board.AddTalk(new(true, "Why?"));
        _board.AddTalk(new(false, "Because."));
        Assert.Equal(3, _changes);
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
        Assert.Equal([new(true, "Why?"), new(false, "Because.")], _board.State.Talk);
        Assert.False(_board.Undo());
    }

    [Fact]
    public void Only_board_commands_with_content_are_blocks()
    {
        var blocks = Scenes.SceneTests.Sample().Items.Select(i => i.Command).Where(Blackboard.IsBlock).Select(c => c.GetType()).Distinct();
        Assert.Equal(
            [typeof(BoardText), typeof(Definition), typeof(Formula), typeof(Table), typeof(Steps), typeof(Sketch), typeof(Picture)], blocks);
    }

    [Fact]
    public void Anything_else_cannot_be_put_on_a_board()
    {
        Add("one");
        Assert.Throws<ArgumentException>(() => _board.Add(Answer, Writer.Teacher, new Say("x")));
        Assert.Throws<ArgumentException>(() => _board.Replace("b1", new OpenBoard()));
        Assert.Equal(1, _changes);
    }

    private BoardBlock Only => Assert.Single(_board.State.Blocks);

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private BoardBlock Add(string note) => _board.Add(Answer, Writer.Teacher, Note(note));

    private void AddPicture(string search) => _board.Add(Answer, Writer.Teacher, new Picture(search, "A caption"));
}
