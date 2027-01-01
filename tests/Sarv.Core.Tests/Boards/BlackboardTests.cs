using System.Globalization;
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
    public void The_title_follows_the_first_heading()
    {
        var board = New("");
        board.Add(Answer, Writer.Teacher, Note("one"));
        Assert.Equal("", board.State.Title);
        var heading = board.Add(Answer, Writer.Teacher, Heading("Cells\nand their parts"));
        board.Add(Answer, Writer.Teacher, Heading("The nucleus"));
        Assert.Equal("Cells and their parts", board.State.Title);

        board.Replace(heading.Id, Heading("कोशिका"));
        Assert.Equal("कोशिका", board.State.Title);
        board.Undo();
        Assert.Equal("Cells and their parts", board.State.Title);
        board.Remove(heading.Id);
        Assert.Equal("The nucleus", board.State.Title);
    }

    [Fact]
    public void Without_a_heading_the_first_question_is_the_title()
    {
        var board = New("");
        board.AddTalk(new(false, "Hello."));
        Assert.Equal("", board.State.Title);
        board.AddTalk(new(true, "Why is the sky blue in the day, and why does it turn red when the sun goes down?"));
        board.AddTalk(new(true, "And at night?"));
        Assert.Equal("Why is the sky blue in the day, and why does it turn red…", board.State.Title);
        board.Add(Answer, Writer.Teacher, Heading("The sky"));
        Assert.Equal("The sky", board.State.Title);
    }

    [Fact]
    public void A_title_without_spaces_is_shortened_too()
    {
        var board = New("");
        board.AddTalk(new(true, string.Concat(Enumerable.Repeat("क्षि", 100))));
        Assert.InRange(new StringInfo(board.State.Title).LengthInTextElements, 50, 61);
        Assert.EndsWith("क्षि…", board.State.Title, StringComparison.Ordinal);
    }

    [Fact]
    public void A_title_that_was_given_stays_and_is_no_step()
    {
        var board = New("");
        board.Add(Answer, Writer.Teacher, Heading("Cells"));
        var changes = 0;
        board.Changed += () => changes++;
        Assert.True(board.Rename("  For the test on Friday "));
        Assert.False(board.Rename("For the test on Friday"));
        Assert.False(board.Rename("  "));
        Assert.Equal(1, changes);
        board.Add(Answer, Writer.Teacher, Heading("The nucleus"));
        board.Undo();
        board.Undo();
        Assert.Empty(board.State.Blocks);
        Assert.Equal("For the test on Friday", board.State.Title);
        Assert.False(board.Undo());

        // Also when it comes back from its file.
        Assert.True(board.State.IsTitleGiven);
        var again = new Blackboard(board.State);
        again.Add(Answer, Writer.Teacher, Heading("The nucleus"));
        Assert.Equal(("For the test on Friday", true), (again.State.Title, again.State.IsTitleGiven));
    }

    [Fact]
    public void A_board_from_a_file_goes_on_following_its_heading()
    {
        var board = New("");
        var heading = board.Add(Answer, Writer.Teacher, Heading("Cells"));
        var again = new Blackboard(board.State);
        Assert.Same(board.State, again.State);
        again.Replace(heading.Id, Heading("The parts of a cell"));
        Assert.Equal(("The parts of a cell", false), (again.State.Title, again.State.IsTitleGiven));

        // The same words, but now the student wants them.
        Assert.True(again.Rename("The parts of a cell"));
        again.Undo();
        again.Replace(heading.Id, Heading("Cells"));
        Assert.Equal(("The parts of a cell", true), (again.State.Title, again.State.IsTitleGiven));
    }

    /// <summary>Or every look at it would write its file anew.</summary>
    [Fact]
    public void Opening_alone_changes_no_title()
    {
        var old = new BoardState(Guid.NewGuid(), "From long ago", DateTimeOffset.UnixEpoch, new(1512, 960), [], [], []);
        Assert.Same(old, new Blackboard(old).State);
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
        Assert.False(_board.SetPicture("b9", Wanted("leaf"), Leaf));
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
        Assert.True(_board.SetPicture("b1", Wanted("leaf"), Leaf));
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
        Assert.False(_board.SetPicture("b1", Wanted("leaf"), Leaf));
        Assert.Equal(2, _changes);
        _board.Undo();
        Assert.Equal(Leaf, Only.Picture);
    }

    [Fact]
    public void Another_picture_or_a_note_does_not_keep_the_old_picture()
    {
        AddPicture("leaf");
        _board.SetPicture("b1", Wanted("leaf"), Leaf);
        _board.Replace("b1", new Picture("leaf", "Another caption"));
        Assert.Equal(Leaf, Only.Picture);

        _board.Replace("b1", new Picture("root", "A root"));
        Assert.Null(Only.Picture);
        var root = Leaf with { Credit = "Root" };
        _board.SetPicture("b1", Wanted("root"), root);
        _board.Replace("b1", Note("No picture"));
        Assert.Null(Only.Picture);

        _board.Undo();
        Assert.Equal(root, Only.Picture);
        _board.Undo();
        Assert.Equal(Leaf, Only.Picture);
    }

    [Fact]
    public void A_late_picture_does_not_land_on_another_one_that_is_wanted_now()
    {
        AddPicture("leaf");
        _board.Replace("b1", Wanted("root"));
        Assert.False(_board.SetPicture("b1", Wanted("leaf"), Leaf));
        Assert.Equal((Wanted("root"), null), (Only.Content, Only.Picture));
        Assert.Equal(2, _changes);

        _board.Undo();
        Assert.Equal((Wanted("leaf"), Leaf), (Only.Content, Only.Picture));
    }

    [Fact]
    public void A_picture_for_a_change_that_was_undone_is_dropped()
    {
        AddPicture("leaf");
        _board.Replace("b1", Wanted("root"));
        _board.Undo();
        Assert.False(_board.SetPicture("b1", Wanted("root"), Leaf));
        Assert.Equal((Wanted("leaf"), null), (Only.Content, Only.Picture));
        Assert.Equal(3, _changes);
    }

    [Fact]
    public void A_new_caption_while_the_picture_is_on_its_way_does_not_lose_it()
    {
        AddPicture("leaf");
        _board.Replace("b1", new Picture("leaf", "Another caption"));
        Assert.True(_board.SetPicture("b1", Wanted("leaf"), Leaf));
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

    public static TheoryData<ScriptCommand> Unreadable =>
    [
        Note(""),
        Note(" \n"),
        new Definition("Osmosis", ""),
        new Definition(" ", "Water moving"),
        new Formula("", "Energy"),
        new Steps([]),
        new Table([], []),
        new Table(["a", "b"], [["1"]]),
        new Picture("leaf", ""),
        new Sketch(0, 300, []),
        new Sketch(400, 300, [new WrittenText("", new(1, 2)), new WrittenText("t", new(1, 2))]),
    ];

    /// <summary>It would be gone when the board is opened again.</summary>
    [Theory]
    [MemberData(nameof(Unreadable))]
    public void What_a_file_could_not_give_back_is_refused(ScriptCommand content)
    {
        Add("one");
        Assert.Throws<ArgumentException>(() => _board.Add(Answer, Writer.Student, content));
        Assert.Throws<ArgumentException>(() => _board.Replace("b1", content));
        Assert.Equal(Note("one"), Only.Content);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void Parts_that_may_be_empty_are_not_refused()
    {
        _board.Add(Answer, Writer.Teacher, new Table(["a", ""], [["1", ""]]));
        _board.Add(Answer, Writer.Teacher, new Formula("E=mc^2", ""));
        _board.Add(Answer, Writer.Teacher, new Sketch(400, 300, []));
        Assert.Equal(3, _board.State.Blocks.Count);
    }

    private BoardBlock Only => Assert.Single(_board.State.Blocks);

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private static BoardText Heading(string text) => new(BoardTextKind.Heading, text);

    private static Blackboard New(string title) => new(new(Guid.NewGuid(), title, DateTimeOffset.UnixEpoch, new(1512, 960), [], [], []));

    private BoardBlock Add(string note) => _board.Add(Answer, Writer.Teacher, Note(note));

    [Fact]
    public void A_picture_that_cannot_be_had_leaves_its_caption_as_a_note()
    {
        AddPicture("leaf");
        _board.Pin("b1", new(5, 6));
        Assert.True(_board.GiveUpPicture("b1", Wanted("leaf")));
        Assert.Equal((Note("A caption"), new Pt(5, 6)), (Only.Content, Only.PinnedAt));

        // Not a step: the empty frame never comes back.
        _board.Undo();
        Assert.Equal((Note("A caption"), null), (Only.Content, Only.PinnedAt));
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
    }

    [Fact]
    public void Only_the_picture_that_was_searched_for_is_given_up()
    {
        AddPicture("leaf");
        Assert.False(_board.GiveUpPicture("b9", Wanted("leaf")));
        Assert.False(_board.GiveUpPicture("b1", Wanted("root")));
        Assert.Equal(Wanted("leaf"), Only.Content);

        _board.SetPicture("b1", Wanted("leaf"), Leaf);
        _board.GiveUpPicture("b1", Wanted("leaf"));
        Assert.Equal((Wanted("leaf"), Leaf), (Only.Content, Only.Picture));
    }

    [Fact]
    public void A_block_can_be_put_somewhere_in_the_same_step()
    {
        var block = _board.Add(default, Writer.Student, Note("mine"), new(5, 6));
        Assert.Equal((new Pt(5, 6), Writer.Student), (block.PinnedAt, Only.By));
        Assert.Equal(1, _changes);
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
    }

    [Fact]
    public void Whoever_writes_a_block_anew_is_its_writer()
    {
        Add("one");
        _board.Replace("b1", Note("two"), Writer.Student);
        Assert.Equal(Writer.Student, Only.By);
        _board.Undo();
        Assert.Equal((Note("one"), Writer.Teacher), (Only.Content, Only.By));
    }

    [Fact]
    public void Says_whether_there_is_something_to_take_back()
    {
        Assert.False(_board.CanUndo);
        Add("one");
        Assert.True(_board.CanUndo);
        _board.Undo();
        Assert.False(_board.CanUndo);
    }

    /// <summary>A block that no pen can write is not to come back, and taking back must not need two tries.</summary>
    [Fact]
    public void A_forgotten_block_is_in_no_step_any_more()
    {
        Add("one");
        Add("impossible");
        _board.Pin("b1", new(5, 6));
        _board.Pin("b2", new(7, 8));
        Assert.True(_board.Forget("b2"));
        Assert.Equal(("b1", new Pt(5, 6)), (Only.Id, Only.PinnedAt));

        _board.Undo();
        Assert.Equal(("b1", null), (Only.Id, Only.PinnedAt));
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
        Assert.False(_board.CanUndo);
        Assert.Equal("b3", Add("three").Id);
    }

    [Fact]
    public void Also_one_that_was_removed_can_be_forgotten()
    {
        Add("one");
        Add("impossible");
        _board.Remove("b2");
        var changes = _changes;
        Assert.True(_board.Forget("b2"));
        Assert.False(_board.Forget("b9"));
        Assert.Equal(changes + 1, _changes);
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
    }

    /// <summary>For a change that no pen can write. The student must not have to take back what they never saw.</summary>
    [Fact]
    public void A_change_that_is_taken_back_was_never_there()
    {
        Add("one");
        var before = Only;
        var bad = new BoardText(BoardTextKind.Note, "impossible");
        _board.Replace("b1", bad, Writer.Student);
        _board.Pin("b1", new(5, 6));
        Assert.True(_board.TakeBack("b1", bad, before));
        Assert.Equal(before with { PinnedAt = new(5, 6) }, Only);
        _board.Undo();
        Assert.Equal(before, Only);
        _board.Undo();
        Assert.Empty(_board.State.Blocks);
        Assert.False(_board.CanUndo);
    }

    /// <summary>Somebody else wrote there meanwhile.</summary>
    [Fact]
    public void Taking_back_a_change_leaves_what_came_after_it()
    {
        Add("one");
        var before = Only;
        var bad = new BoardText(BoardTextKind.Note, "impossible");
        _board.Replace("b1", bad);
        _board.Replace("b1", new BoardText(BoardTextKind.Note, "mine"), Writer.Student);
        _board.TakeBack("b1", bad, before);
        Assert.Equal(new BoardText(BoardTextKind.Note, "mine"), Only.Content);
        _board.Undo();
        Assert.Equal(before, Only);
        Assert.False(_board.TakeBack("b1", bad, before));
    }

    private void AddPicture(string search) => _board.Add(Answer, Writer.Teacher, Wanted(search));

    private static Picture Wanted(string search) => new(search, "A caption");
}
