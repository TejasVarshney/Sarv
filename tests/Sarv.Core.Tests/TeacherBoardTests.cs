using Sarv.Core.Ai;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;

namespace Sarv.Core.Tests.Teaching;

/// <summary>Answers on the blackboard.</summary>
public class TeacherBoardTests
{
    private const string Deep = "Explain cells in depth";

    private static readonly Circle Nucleus = Lesson.Nucleus;
    private static readonly BoardText Cells = Lesson.Cells;
    private static readonly BoardText Small = Lesson.Small;
    private static readonly MonitorInfo Second = new(@"\\.\DISPLAY2", new(2000, 0, 1000, 800), 1, false);

    [Fact]
    public async Task In_depth_goes_straight_to_the_board()
    {
        await using var lesson = new Lesson();
        (BoardWish By, TimeSpan Took)? opened = null;
        lesson.Teacher.BoardOpened += (by, took) => opened = (by, took);
        lesson.Tutor.Answers.Enqueue(new([new Say("Cells."), Cells]));
        lesson.Recognizer.NextText = Deep;
        await lesson.SpeakAsync();
        await lesson.RunUntilIdleAsync();

        var asked = Assert.Single(lesson.Tutor.Questions);
        Assert.Equal((Deep, lesson.Board.Sight.Id), (asked.Text, asked.Board?.Id));
        Assert.Same(asked.Picture, lesson.Board.From);
        Assert.Equal(asked.Picture.Monitor, lesson.Board.Monitor);
        Assert.Equal([Cells], lesson.Board.Sight.Blocks.Select(b => b.Content));
        Assert.Equal(BoardWish.Asked, opened?.By);
        Assert.Equal(0, lesson.Log.Count("begin"));
    }

    [Fact]
    public async Task The_AI_can_send_a_question_to_the_board()
    {
        await using var lesson = new Lesson();
        BoardWish? by = null;
        lesson.Teacher.BoardOpened += (wish, _) => by = wish;
        lesson.Tutor.Answers.Enqueue(new([new OpenBoard(), new Say("Left out."), Nucleus]));
        lesson.Tutor.Answers.Enqueue(new([new Say("Cells."), Cells]));
        lesson.Teacher.Ask("How do cells live?");
        await lesson.RunUntilIdleAsync();

        Assert.Equal(2, lesson.Tutor.Questions.Count);
        var (quick, deep) = (lesson.Tutor.Questions[0], lesson.Tutor.Questions[1]);
        Assert.Null(quick.Board);
        Assert.NotNull(deep.Board);
        Assert.Equal(quick.Text, deep.Text);
        Assert.Same(quick.Picture, deep.Picture);
        Assert.Same(quick.Picture, lesson.Board.From);
        Assert.Equal(0, lesson.Log.Count("prepare Left out.") + lesson.Log.Count("draw"));
        Assert.Equal(1, lesson.Log.Count("write"));
        Assert.Equal(BoardWish.ByAi, by);
        Assert.False(lesson.Tutor.WasAskedTwiceAtOnce);
    }

    /// <summary>The AI was told to say nothing else. If it goes on, the student must not wait for the end of it.</summary>
    [Fact]
    public async Task An_AI_that_goes_on_after_sending_it_there_is_stopped()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new OpenBoard(), new Say("More.")]) { Between = TimeSpan.FromSeconds(20) });
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        lesson.Teacher.Ask("How do cells live?");
        await lesson.UntilAsync(() => lesson.Log.IndexOf("board is open") >= 0);
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 1);
        lesson.Time.Advance(TimeSpan.FromSeconds(1));
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        Assert.False(lesson.Tutor.WasAskedTwiceAtOnce);
        await lesson.RunUntilIdleAsync();
        Assert.Single(lesson.Board.Sight.Blocks);
    }

    [Fact]
    public async Task What_goes_wrong_after_the_question_went_to_the_board_does_not_matter()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new OpenBoard()], new AiException(AiFailure.Stopped, "cut")));
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        lesson.Teacher.Ask("How do cells live?");
        await lesson.RunUntilIdleAsync();
        Assert.Single(lesson.Board.Sight.Blocks);
    }

    [Fact]
    public async Task An_offer_only_shows_a_button()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("Cells live."), Nucleus, new OfferBoard()]));
        lesson.Tutor.Answers.Enqueue(new([new Say("Yes.")]));
        lesson.Teacher.Ask("How do cells live?");
        await lesson.RunUntilIdleAsync();
        Assert.True(lesson.Teacher.View.OffersBoard);
        Assert.False(lesson.Board.IsOpen);
        Assert.Single(lesson.Tutor.Questions);

        lesson.Teacher.Ask("Are they small?");
        await lesson.UntilAsync(() => lesson.Teacher.View.State != TeacherState.Idle);
        Assert.False(lesson.Teacher.View.OffersBoard);
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        Assert.False(lesson.Teacher.View.OffersBoard);
    }

    /// <summary>By then the student may look at something else.</summary>
    [Fact]
    public async Task Going_deeper_asks_the_same_with_the_picture_of_then()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("Cells live."), new OfferBoard()]));
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        BoardWish? by = null;
        lesson.Teacher.BoardOpened += (wish, _) => by = wish;
        lesson.Teacher.Ask("How do cells live?");
        await lesson.RunUntilIdleAsync();

        lesson.Teacher.GoDeeper();
        await lesson.RunAsync(() => lesson.Board.IsOpen && lesson.Teacher.View.State == TeacherState.Idle && lesson.Tutor.Questions.Count == 2);
        var (quick, deep) = (lesson.Tutor.Questions[0], lesson.Tutor.Questions[1]);
        Assert.Equal("How do cells live?", deep.Text);
        Assert.NotNull(deep.Board);
        Assert.Same(quick.Picture, deep.Picture);
        Assert.Equal(BoardWish.Button, by);
        Assert.Equal(1, lesson.Log.Count("picture"));
    }

    [Fact]
    public async Task Speech_and_writing_go_together()
    {
        await using var lesson = new Lesson();
        lesson.Board.Length = TimeSpan.FromSeconds(3);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells, new Say("Two."), Small]));
        lesson.Teacher.Ask(Deep);
        await lesson.RunUntilIdleAsync();
        lesson.InOrder(
            "say One.", """write {"heading":"Cells"}""", "said One.", """written {"heading":"Cells"}""",
            "say Two.", """write {"note":"Cells are small"}""", "said Two.");
    }

    [Fact]
    public async Task The_AI_is_asked_while_the_board_still_opens()
    {
        await using var lesson = new Lesson();
        lesson.Board.OpenDelay = TimeSpan.FromSeconds(3);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("say One.") >= 0);
        Assert.False(lesson.Board.IsOpen);
        Assert.Equal(0, lesson.Log.Count("write"));
        await lesson.RunUntilIdleAsync();
        lesson.InOrder("say One.", "board is open", "write");
    }

    [Fact]
    public async Task On_an_open_board_every_question_is_for_it()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        await ((IBoardStage)lesson.Board).OpenAsync(Second, null, TestContext.Current.CancellationToken);
        lesson.Tutor.Answers.Enqueue(new([new Say("Yes."), Small]));
        lesson.Recognizer.NextText = "Are they small?";
        var opened = lesson.Log.Count("board open");
        await lesson.SpeakAsync();
        await lesson.RunAsync(() => lesson.Board.Sight.Blocks.Count == 2 && lesson.Teacher.View.State == TeacherState.Idle);

        var asked = lesson.Tutor.Questions[^1];
        Assert.Equal(Second, asked.Picture.Monitor);
        Assert.Equal([Cells], asked.Board!.Blocks.Select(b => b.Content));
        Assert.Equal(opened, lesson.Log.Count("board open"));

        // With one that is typed it is the same.
        lesson.Teacher.Ask("And now?");
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 3);
        Assert.Equal(Second, lesson.Tutor.Questions[^1].Picture.Monitor);
        Assert.NotNull(lesson.Tutor.Questions[^1].Board);
    }

    [Fact]
    public async Task The_AI_for_the_board_gets_ready_while_it_is_open()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        lesson.Key.Raise(TalkKeyEvent.Pressed);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("tutor prepare for the board") >= 0);
    }

    /// <summary>What is not in the talk of a board is unknown to an AI that sees the board for the first time.</summary>
    [Fact]
    public async Task Everything_asked_and_heard_on_the_board_is_in_its_talk()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("On the screen.")]));
        lesson.Teacher.Ask("What?");
        await lesson.RunUntilIdleAsync();
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells, new Say("Two."), new Say("Never.")]));
        lesson.Teacher.Ask(Deep);
        await lesson.RunAsync(() => lesson.Log.IndexOf("say Two.") >= 0);
        lesson.Settings.Save(lesson.Settings.Current with { Muted = true });
        await lesson.UntilAsync(() => lesson.Teacher.View.Caption is { Text: "Two.", IsSpoken: false });
        lesson.Teacher.Stop();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle);

        Assert.Equal([new(true, Deep), new(false, "One."), new(false, "Two.")], lesson.Board.Sight.Talk);

        // The question itself is not told twice.
        Assert.Empty(lesson.Tutor.Questions[1].Board!.Talk);
    }

    [Fact]
    public async Task A_question_asked_again_is_in_the_talk_once()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One.")], new AiException(AiFailure.Stopped, "cut")));
        lesson.Tutor.Answers.Enqueue(new([new Say("Two.")], new AiException(AiFailure.Stopped, "cut")));
        lesson.Tutor.Answers.Enqueue(new([new Say("Three.")]));
        lesson.Tutor.Answers.Enqueue(new([new Say("Four.")]));
        lesson.Teacher.Ask(Deep);
        await lesson.RunAsync(() => lesson.Teacher.View.CanContinue);
        lesson.Teacher.Continue();
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 2 && lesson.Teacher.View.CanRetry);
        lesson.Teacher.Retry();
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 3 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Equal([new(true, Deep), new(false, "One."), new(false, "Two."), new(false, "Three.")], lesson.Board.Sight.Talk);

        // The same words as a new question are one.
        lesson.Teacher.Ask(Deep);
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 4 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Equal(2, lesson.Board.Sight.Talk.Count(t => t.IsStudent));
    }

    /// <summary>It failed before it came to the board, so the board does not know it yet.</summary>
    [Fact]
    public async Task A_question_that_reaches_the_board_only_when_asked_again_is_in_its_talk()
    {
        await using var lesson = new Lesson();
        lesson.Screen.IsUnavailable = true;
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Teacher.View.Problem == TeacherProblem.ScreenUnavailable);
        lesson.Screen.IsUnavailable = false;
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        lesson.Teacher.Retry();
        await lesson.RunUntilIdleAsync();
        Assert.Equal([new(true, Deep)], lesson.Board.Sight.Talk);
    }

    /// <summary>As when the board of a question before was called off in the very moment it came.</summary>
    [Fact]
    public async Task A_board_that_comes_while_the_student_is_heard_gets_the_question()
    {
        await using var lesson = new Lesson();
        lesson.Recognizer.Delay = TimeSpan.FromSeconds(1);
        lesson.Recognizer.NextText = "Are they small?";
        lesson.Tutor.Answers.Enqueue(new([new Say("Yes."), Small]));
        await lesson.SpeakAsync();
        await lesson.UntilAsync(() => lesson.Log.IndexOf("transcribe") >= 0);
        await ((IBoardStage)lesson.Board).OpenAsync(Second, null, TestContext.Current.CancellationToken);
        await lesson.UntilAsync(() => lesson.Stage.Hidden);
        await lesson.RunUntilIdleAsync();

        var asked = Assert.Single(lesson.Tutor.Questions);
        Assert.Equal((Second, true), (asked.Picture.Monitor, asked.Board is not null));
        Assert.Equal([Small], lesson.Board.Sight.Blocks.Select(b => b.Content));
        Assert.Equal((0, true), (lesson.Log.Count("begin"), lesson.Stage.Hidden));
    }

    [Fact]
    public async Task A_new_question_while_the_board_opens_calls_it_off()
    {
        await using var lesson = new Lesson();
        lesson.Board.OpenDelay = TimeSpan.FromSeconds(3);
        lesson.Tutor.Answers.Enqueue(new([Cells]) { BeforeFirst = TimeSpan.FromSeconds(10) });
        lesson.Tutor.Answers.Enqueue(new([new Say("Yes."), Nucleus]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("board open") >= 0 && lesson.Tutor.Questions.Count == 1);
        lesson.Teacher.Ask("Are they small?");
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 2 && lesson.Teacher.View.State == TeacherState.Idle);
        lesson.Time.Advance(TimeSpan.FromSeconds(10));
        await Lesson.SettleAsync();
        Assert.Null(lesson.Tutor.Questions[1].Board);
        Assert.Equal((false, 0, 1), (lesson.Board.IsOpen, lesson.Board.Sight.Blocks.Count, lesson.Log.Count("draw")));
        Assert.False(lesson.Key.WatchEscape);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Clear_and_the_close_button_while_the_board_opens_call_it_off(bool isClear)
    {
        await using var lesson = new Lesson();
        lesson.Board.OpenDelay = TimeSpan.FromSeconds(3);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells]) { BeforeFirst = TimeSpan.FromSeconds(1) });
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("board open") >= 0 && lesson.Tutor.Questions.Count == 1);
        if (isClear)
        {
            lesson.Teacher.Clear();
        }
        else
        {
            // As with the button of its window.
            lesson.Board.Close();
        }

        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle && !lesson.Key.WatchEscape);
        lesson.Time.Advance(TimeSpan.FromMinutes(1));
        await Lesson.SettleAsync();
        Assert.Equal((false, TeacherState.Idle), (lesson.Board.IsOpen, lesson.Teacher.View.State));
        Assert.Equal((0, 0), (lesson.Log.Count("write"), lesson.Log.Count("say")));
    }

    [Fact]
    public async Task A_new_question_stops_the_writing()
    {
        await using var lesson = new Lesson();
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([Cells, Small]));
        lesson.Tutor.Answers.Enqueue(new([new BoardText(BoardTextKind.Note, "New")]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);

        lesson.Teacher.Ask("Something else?");
        await lesson.UntilAsync(() => lesson.Log.IndexOf("""finished {"heading":"Cells"}""") >= 0 && lesson.Log.IndexOf("""write {"note":"New"}""") >= 0);
        await lesson.RunUntilIdleAsync();
        Assert.Equal([Cells, new BoardText(BoardTextKind.Note, "New")], lesson.Board.Sight.Blocks.Select(b => b.Content));
    }

    [Fact]
    public async Task Escape_first_stops_then_closes()
    {
        await using var lesson = new Lesson();
        var closed = 0;
        lesson.Teacher.BoardClosed += () => closed++;
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([Cells, Small]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);
        Assert.True(lesson.Key.WatchEscape);

        lesson.Key.Escape();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        await Lesson.SettleAsync();
        Assert.True(lesson.Board.IsOpen);
        Assert.True(lesson.Key.WatchEscape);

        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.IsOpen && closed == 1);
        Assert.False(lesson.Key.WatchEscape);

        // A window below the board may have the keyboard, and the student cannot see what Esc does there.
        Assert.Equal(2, lesson.Key.KeptEscapes);
        Assert.Single(lesson.Board.Sight.Blocks);
    }

    [Fact]
    public async Task Escape_takes_the_list_of_boards_away_first()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        lesson.Board.HasList = true;
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);

        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.HasList);
        await Lesson.SettleAsync();
        Assert.NotEqual(TeacherState.Idle, lesson.Teacher.View.State);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        Assert.True(lesson.Board.IsOpen);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.IsOpen);
    }

    [Fact]
    public async Task Escape_leaves_an_open_text_box_before_the_list()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        (lesson.Board.HasTextBox, lesson.Board.HasList) = (true, true);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.HasTextBox);
        await Lesson.SettleAsync();
        Assert.True(lesson.Board.HasList);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.HasList);
        Assert.True(lesson.Board.IsOpen);
    }

    [Fact]
    public async Task Before_another_board_comes_the_answer_is_over()
    {
        await using var lesson = new Lesson();
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells, Small]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);

        await lesson.Board.EndsAnswer!().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var (blocks, talk) = (lesson.Board.Sight.Blocks.Count, lesson.Board.Sight.Talk.Count);
        Assert.Equal(TeacherState.Idle, lesson.Teacher.View.State);
        lesson.Time.Advance(TimeSpan.FromSeconds(60));
        await Lesson.SettleAsync();
        Assert.Equal((blocks, talk), (lesson.Board.Sight.Blocks.Count, lesson.Board.Sight.Talk.Count));
        Assert.True(lesson.Board.IsOpen);
    }

    [Fact]
    public async Task Escape_for_another_window_leaves_the_board_open()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        lesson.Board.OwnsEscape = false;
        lesson.Key.Escape();
        await Lesson.SettleAsync();
        Assert.Equal((true, 0), (lesson.Board.IsOpen, lesson.Key.KeptEscapes));

        // An answer is stopped all the same, as on the screen.
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([Small]));
        lesson.Teacher.Ask("More?");
        await lesson.UntilAsync(() => lesson.Log.Count("write") == 2);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        Assert.True(lesson.Board.IsOpen);
    }

    /// <summary>The window that has the keyboard may close with this very key, and then the board would seem to be meant.</summary>
    [Fact]
    public async Task Whose_Escape_it_is_is_asked_when_it_is_pressed()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        lesson.Board.OwnsEscape = false;
        lesson.Key.Escape();
        lesson.Board.OwnsEscape = true;
        await Lesson.SettleAsync();
        Assert.True(lesson.Board.IsOpen);
    }

    [Fact]
    public async Task Closing_the_board_stops_its_answer()
    {
        await using var lesson = new Lesson();
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells, Small]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);

        // As with the button of its window.
        lesson.Board.Close();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle && lesson.Log.IndexOf("silenced One.") >= 0);
        lesson.Time.Advance(TimeSpan.FromMinutes(1));
        await Lesson.SettleAsync();
        Assert.Equal(1, lesson.Log.Count("write"));
        Assert.Equal(TeacherState.Idle, lesson.Teacher.View.State);
    }

    [Theory]
    [InlineData("Clear that")]
    [InlineData("साफ करो")]
    [InlineData(null)]
    public async Task Clear_on_the_board_starts_a_new_one(string? said)
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([Nucleus]));
        lesson.Teacher.Ask("What?");
        await lesson.RunUntilIdleAsync();
        await lesson.OpenBoardAsync();
        if (said is null)
        {
            lesson.Teacher.Clear();
        }
        else
        {
            lesson.Recognizer.NextText = said;
            await lesson.SpeakAsync();
        }

        await lesson.UntilAsync(() => lesson.Log.IndexOf("board new") >= 0 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.True(lesson.Board.IsOpen);
        Assert.Empty(lesson.Board.Sight.Blocks);
        Assert.Equal(0, lesson.Log.Count("clear"));
        Assert.Single(lesson.Stage.Items);
    }

    [Fact]
    public async Task Undo_on_the_board_is_for_the_board()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        lesson.Tutor.Answers.Enqueue(new([Small]) { BeforeFirst = TimeSpan.FromSeconds(3) });

        // While the AI still thinks, there is nothing of this answer to take back.
        lesson.Teacher.Ask("More?");
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        lesson.Teacher.Undo();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Single(lesson.Board.Sight.Blocks);

        lesson.Recognizer.NextText = "undo";
        await lesson.SpeakAsync();
        await lesson.UntilAsync(() => lesson.Board.Sight.Blocks.Count == 0);
        Assert.Equal(0, lesson.Log.Count("undo") + lesson.Log.Count("remove"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Screen_drawings_are_hidden_and_come_back(bool wereHidden)
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([Nucleus]));
        lesson.Teacher.Ask("What?");
        await lesson.RunUntilIdleAsync();
        lesson.Stage.Hidden = wereHidden;
        await lesson.OpenBoardAsync();
        Assert.True(lesson.Stage.Hidden);

        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.IsOpen && lesson.Stage.Hidden == wereHidden);
        Assert.Single(lesson.Stage.Items);
    }

    [Fact]
    public async Task Drawings_for_the_screen_are_left_out_on_the_board()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new(
            [Nucleus, new Change("b1", Small), new Prefer("short"), new OfferBoard(), new OpenBoard(), new Picture("Cell", "A cell"), new Say("Done.")]));
        lesson.Teacher.Ask(Deep);
        await lesson.RunUntilIdleAsync();
        Assert.Equal(0, lesson.Log.Count("draw"));
        Assert.Equal([new Picture("Cell", "A cell")], lesson.Board.Sight.Blocks.Select(b => b.Content));
        Assert.Equal(1, lesson.Log.Count("said Done."));
        Assert.False(lesson.Teacher.View.OffersBoard);
    }

    [Fact]
    public async Task A_change_rewrites_the_block_in_its_place()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        var (before, answer) = (lesson.Board.Sight.Blocks[0], new BoardText(BoardTextKind.Heading, "Life"));
        lesson.Tutor.Answers.Enqueue(new([new Say("Shorter."), new Change(before.Id, answer), new Say("Done."), Small]));
        lesson.Teacher.Ask("Make it shorter");
        await lesson.RunAsync(() => lesson.Log.Count("said Done.") == 1 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Equal([(before.Id, Writer.Teacher, answer), ("b2", Writer.Teacher, Small)], lesson.Board.Sight.Blocks);

        // It waits for its sentence, and the next sentence for it.
        lesson.InOrder("say Shorter.", $"write {ScriptWriter.Line(new Change(before.Id, answer))}", "say Done.");
        lesson.Teacher.Undo();
        lesson.Teacher.Undo();
        await lesson.UntilAsync(() => lesson.Log.Count("board undo") == 2);
        Assert.Equal([before], lesson.Board.Sight.Blocks);
    }

    [Fact]
    public async Task A_change_of_a_missing_block_is_left_out()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        var before = lesson.Board.Sight.Blocks;
        lesson.Tutor.Answers.Enqueue(new([new Change("b9", Small)]));
        lesson.Teacher.Ask("Make it shorter");

        // Nothing came of this answer, and the student hears that.
        await lesson.RunAsync(() => lesson.Teacher.View.Problem == TeacherProblem.NothingUsable);
        Assert.Equal(before, lesson.Board.Sight.Blocks);
        Assert.Equal(0, lesson.Log.Count("write {\"change\""));
    }

    [Fact]
    public async Task A_preference_is_remembered()
    {
        await using var lesson = new Lesson();
        var told = new List<string?>();
        lesson.Teacher.Remembered += told.Add;
        await lesson.OpenBoardAsync();
        await SayAsync("short notes");
        await SayAsync("Short notes");
        Assert.Equal(["short notes"], lesson.Settings.Current.Preferences);
        for (var i = 2; i <= 11; i++)
        {
            await SayAsync($"wish {i}");
        }

        // The oldest makes room.
        Assert.Equal(Enumerable.Range(2, 10).Select(i => $"wish {i}"), lesson.Settings.Current.Preferences);
        Assert.Equal(12, told.Count);
        Assert.All(told, Assert.Null);

        async Task SayAsync(string wish)
        {
            // Without a sentence or a block, this is still an answer.
            var asked = lesson.Tutor.Questions.Count;
            lesson.Tutor.Answers.Enqueue(new([new Prefer(wish)]));
            lesson.Teacher.Ask("From now on");
            await lesson.RunAsync(() => lesson.Tutor.Questions.Count > asked && lesson.Teacher.View.State == TeacherState.Idle);
        }
    }

    [Fact]
    public async Task A_preference_that_cannot_be_saved_is_said_and_the_answer_goes_on()
    {
        await using var lesson = new Lesson();
        var told = new List<string?>();
        lesson.Teacher.Remembered += told.Add;
        lesson.Settings.Fail = new IOException("The disk is full.");
        lesson.Tutor.Answers.Enqueue(new([new Prefer("short notes"), Cells]));
        lesson.Teacher.Ask(Deep);
        await lesson.RunUntilIdleAsync();
        Assert.Equal(["The disk is full."], told);
        Assert.Equal([Cells], lesson.Board.Sight.Blocks.Select(b => b.Content));
    }

    /// <summary>What the student stopped before it was its turn does not count.</summary>
    [Fact]
    public async Task A_preference_waits_its_turn_in_the_answer()
    {
        await using var lesson = new Lesson();
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([Cells, new Prefer("short notes")]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);
        lesson.Teacher.Stop();
        await lesson.UntilAsync(() => lesson.Log.Count("finished") == 1);
        await Lesson.SettleAsync();
        Assert.Empty(lesson.Settings.Current.Preferences);
    }

    [Fact]
    public async Task A_block_that_fails_does_not_end_the_answer()
    {
        await using var lesson = new Lesson();
        lesson.Board.FailOnce = true;
        lesson.Tutor.Answers.Enqueue(new([Cells, Small]));
        lesson.Teacher.Ask(Deep);
        await lesson.RunUntilIdleAsync();
        Assert.Equal([Small], lesson.Board.Sight.Blocks.Select(b => b.Content));
    }

    [Fact]
    public async Task The_board_that_cannot_open_is_a_problem_with_retry()
    {
        await using var lesson = new Lesson();
        lesson.Board.FailToOpen = new InvalidOperationException("No graphics card.");
        lesson.Tutor.Answers.Enqueue(new([new OpenBoard()]));

        // The problem does not wait for the AI.
        lesson.Tutor.Answers.Enqueue(new([Cells]) { BeforeFirst = TimeSpan.FromSeconds(20) });
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        lesson.Teacher.Ask("How do cells live?");
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal((TeacherProblem.BoardUnavailable, true), (lesson.Teacher.View.Problem, lesson.Teacher.View.CanRetry));
        Assert.False(lesson.Key.WatchEscape);

        // It does not have to be sent to the board a second time.
        lesson.Board.FailToOpen = null;
        lesson.Teacher.Retry();
        await lesson.RunAsync(() => lesson.Board.Sight.Blocks.Count == 1 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.NotNull(lesson.Tutor.Questions[^1].Board);
        Assert.Equal("How do cells live?", lesson.Tutor.Questions[^1].Text);
    }

    [Fact]
    public async Task A_board_that_never_opens_is_a_problem_too()
    {
        await using var lesson = new Lesson();
        lesson.Board.OpenDelay = TimeSpan.FromHours(1);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells]));
        lesson.Teacher.Ask(Deep);
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal(TeacherProblem.BoardUnavailable, lesson.Teacher.View.Problem);
    }

    [Fact]
    public async Task When_the_AI_fails_the_board_opens_and_stays()
    {
        await using var lesson = new Lesson();
        lesson.Board.OpenDelay = TimeSpan.FromSeconds(1);
        lesson.Tutor.Answers.Enqueue(new([], new AiException(AiFailure.Offline, "no net")));
        lesson.Teacher.Ask(Deep);
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal((TeacherProblem.Offline, true), (lesson.Teacher.View.Problem, lesson.Teacher.View.CanRetry));
        Assert.True(lesson.Board.IsOpen);

        // The board is empty. What the student asked about is the page below it, however often it fails.
        lesson.Tutor.Answers.Enqueue(new([], new AiException(AiFailure.Offline, "no net")));
        for (var tries = 2; tries <= 3; tries++)
        {
            lesson.Teacher.Retry();
            await lesson.RunAsync(() => lesson.Tutor.Questions.Count == tries && lesson.Teacher.View.State is TeacherState.Problem or TeacherState.Idle);
            Assert.Same(lesson.Tutor.Questions[0].Picture, lesson.Tutor.Questions[^1].Picture);
        }

        Assert.Equal(1, lesson.Log.Count("picture"));
    }

    [Fact]
    public async Task Retry_after_going_deeper_failed_carries_the_same_picture()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("Cells live."), new OfferBoard()]));
        lesson.Tutor.Answers.Enqueue(new([new Say("First.")], new AiException(AiFailure.Stopped, "cut")));
        lesson.Teacher.Ask("How do cells live?");
        await lesson.RunUntilIdleAsync();
        lesson.Teacher.GoDeeper();
        await lesson.RunAsync(() => lesson.Teacher.View is { Problem: TeacherProblem.CutShort, CanRetry: true, CanContinue: true });

        // Only said, and nothing written: the rest is about the same page as well.
        lesson.Tutor.Answers.Enqueue(new([], new AiException(AiFailure.Offline, "no net")));
        lesson.Teacher.Continue();
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 3 && lesson.Teacher.View.Problem == TeacherProblem.Offline);
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        lesson.Teacher.Retry();
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 4 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.All(lesson.Tutor.Questions, q => Assert.Same(lesson.Tutor.Questions[0].Picture, q.Picture));
        Assert.Equal(1, lesson.Log.Count("picture"));
    }

    /// <summary>From the first block on, the board is what the student sees and talks about. Without the board, it is the screen.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Retry_looks_anew_once_something_is_written_or_the_board_is_gone(bool isWritten)
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new(isWritten ? [Cells] : [], new AiException(AiFailure.Stopped, "cut")));
        lesson.Teacher.Ask(Deep);
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        if (!isWritten)
        {
            lesson.Board.Close();
        }

        lesson.Teacher.Retry();
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 2);
        Assert.Equal(2, lesson.Log.Count("picture"));
    }

    [Fact]
    public async Task The_first_question_on_an_empty_board_is_about_the_page_it_was_opened_from()
    {
        await using var lesson = new Lesson();
        lesson.Teacher.OpenBoard();
        await lesson.UntilAsync(() => lesson.Board.IsOpen && lesson.Teacher.View.State == TeacherState.Idle);
        var page = lesson.Board.From;
        lesson.Tutor.Answers.Enqueue(new([], new AiException(AiFailure.Offline, "no net")));
        lesson.Teacher.Ask("What is this?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);

        // Spoken, and in other words: still the first that gets an answer.
        lesson.Recognizer.NextText = "What do I see here?";
        lesson.Tutor.Answers.Enqueue(new([Cells]));
        await lesson.SpeakAsync();
        await lesson.RunAsync(() => lesson.Board.Sight.Blocks.Count == 1 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.NotNull(page);
        Assert.Equal([page, page], lesson.Tutor.Questions.Select(q => q.Picture));
        Assert.Equal(1, lesson.Log.Count("picture"));

        lesson.Teacher.Ask("And this?");
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 3);
        Assert.NotSame(page, lesson.Tutor.Questions[2].Picture);
        Assert.Equal(2, lesson.Log.Count("picture"));
    }

    [Fact]
    public async Task With_another_window_over_the_empty_board_the_picture_is_of_now()
    {
        await using var lesson = new Lesson();
        lesson.Teacher.OpenBoard();
        await lesson.UntilAsync(() => lesson.Board.IsOpen && lesson.Teacher.View.State == TeacherState.Idle);
        lesson.Board.IsUnderOthers = true;
        lesson.Teacher.Ask("What is this?");
        await lesson.RunAsync(() => lesson.Tutor.Questions.Count == 1);
        Assert.NotSame(lesson.Board.From, lesson.Tutor.Questions[0].Picture);
        Assert.Equal(2, lesson.Log.Count("picture"));
    }

    /// <summary>As the button "Board" does. Otherwise it would talk on, and draw below the board.</summary>
    [Fact]
    public async Task An_answer_on_the_screen_ends_before_the_list_of_boards_comes()
    {
        await using var lesson = new Lesson();
        await lesson.StartAnswerAsync();
        await lesson.Teacher.MakeWayForBoardAsync();
        Assert.Equal(TeacherState.Idle, lesson.Teacher.View.State);

        // One on the board itself goes on below the list.
        await lesson.OpenBoardAsync();
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Small]) { Between = TimeSpan.FromSeconds(5) });
        lesson.Teacher.Ask("And now?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Answering);
        await lesson.Teacher.MakeWayForBoardAsync();
        Assert.Equal(TeacherState.Answering, lesson.Teacher.View.State);
    }

    [Fact]
    public async Task After_a_failure_Esc_is_for_the_board()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([], new AiException(AiFailure.Offline, "no net")));
        lesson.Teacher.Ask(Deep);
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.IsOpen);
    }

    [Fact]
    public async Task The_button_opens_the_board_and_asks_nobody()
    {
        await using var lesson = new Lesson();
        BoardWish? by = null;
        lesson.Teacher.BoardOpened += (wish, _) => by = wish;
        lesson.Board.FailToOpen = new InvalidOperationException("No graphics card.");
        lesson.Teacher.OpenBoard();
        await lesson.UntilAsync(() => lesson.Teacher.View is { Problem: TeacherProblem.BoardUnavailable, CanRetry: true });

        lesson.Board.FailToOpen = null;
        lesson.Teacher.Retry();
        await lesson.UntilAsync(() => lesson.Board.IsOpen && lesson.Teacher.View.State == TeacherState.Idle && by is not null);
        Assert.Equal(BoardWish.Button, by);
        Assert.NotNull(lesson.Board.From);
        Assert.Empty(lesson.Tutor.Questions);
        Assert.Empty(lesson.Board.Sight.Talk);
        await lesson.UntilAsync(() => lesson.Key.WatchEscape);

        // A second click only brings it back, if it is behind another window by now.
        var opened = lesson.Log.Count("board open");
        lesson.Teacher.OpenBoard();
        await lesson.UntilAsync(() => lesson.Log.Count("board to front") == 1);
        Assert.Equal(opened, lesson.Log.Count("board open"));
    }

    /// <summary>
    /// They may have gone to another window and ask about that. So it is in the picture, and the board comes with the first
    /// thing there is to see on it, but not again when they go away once more.
    /// </summary>
    [Theory]
    [InlineData("What is this?")]
    [InlineData("Explain this in detail")]
    public async Task An_open_board_comes_to_the_front_with_the_first_block_of_the_answer(string question)
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        var (pictures, blocks) = (lesson.Log.Count("picture"), lesson.Board.Sight.Blocks.Count);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Small, Cells]) { BeforeFirst = TimeSpan.FromSeconds(3) });
        lesson.Teacher.Ask(question);
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        Assert.Equal((pictures + 1, 0), (lesson.Log.Count("picture"), lesson.Log.Count("board to front")));
        await lesson.RunAsync(() => lesson.Board.Sight.Blocks.Count == blocks + 2 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Equal(1, lesson.Log.Count("board to front"));
        var calls = lesson.Log.Calls.ToList();
        Assert.InRange(calls.IndexOf("board to front"), calls.LastIndexOf("picture"), calls.FindLastIndex(c => c.StartsWith("write ", StringComparison.Ordinal)) - 2);
    }

    [Fact]
    public async Task An_answer_without_a_block_leaves_the_board_where_it_is()
    {
        await using var lesson = new Lesson();
        await lesson.OpenBoardAsync();
        lesson.Tutor.Answers.Enqueue(new([new Say("Yes.")]));
        lesson.Teacher.Ask("Is it?");
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        await lesson.RunUntilIdleAsync();
        Assert.Equal(0, lesson.Log.Count("board to front"));
    }

    /// <summary>Esc takes back only the word then, and neither the text, nor the answer, nor the board.</summary>
    [Fact]
    public async Task Escape_for_a_word_that_is_put_together_is_not_for_the_teacher()
    {
        await using var lesson = new Lesson();
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([Cells, Small]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);
        (lesson.Board.HasTextBox, lesson.Board.IsComposing) = (true, true);
        lesson.Key.Escape();
        await Lesson.SettleAsync();
        Assert.Equal((true, true, 0), (lesson.Board.HasTextBox, lesson.Board.IsOpen, lesson.Key.KeptEscapes));
        Assert.NotEqual(TeacherState.Idle, lesson.Teacher.View.State);

        lesson.Board.IsComposing = false;
        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Board.HasTextBox);
        Assert.Equal(1, lesson.Key.KeptEscapes);
    }

    [Fact]
    public async Task The_button_opens_the_board_also_when_the_screen_cannot_be_read()
    {
        await using var lesson = new Lesson();
        lesson.Screen.Monitor = Second;
        lesson.Screen.IsUnavailable = true;
        lesson.Teacher.OpenBoard();
        await lesson.UntilAsync(() => lesson.Board.IsOpen && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Equal(Second, lesson.Board.Monitor);
        Assert.Null(lesson.Board.From);
    }

    /// <summary>It opens and closes again before the teacher comes to look at it.</summary>
    [Fact]
    public async Task A_board_that_was_there_for_a_moment_leaves_Escape_alone()
    {
        await using var lesson = new Lesson();
        using var isOpen = new ManualResetEventSlim();
        lesson.Teacher.Changed += view =>
        {
            if (view.State == TeacherState.Listening)
            {
                isOpen.Wait(TimeSpan.FromSeconds(10));
            }
            else
            {
                lesson.Board.Close();
            }
        };
        lesson.Key.Raise(TalkKeyEvent.Started);
        lesson.Teacher.Stop();
        await ((IBoardStage)lesson.Board).OpenAsync(Second, null, TestContext.Current.CancellationToken);
        isOpen.Set();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle && !lesson.Board.IsOpen);
        await Lesson.SettleAsync();
        Assert.False(lesson.Key.WatchEscape);
    }

    [Fact]
    public async Task Escape_while_the_board_opens_keeps_it_closed()
    {
        await using var lesson = new Lesson();
        lesson.Board.OpenDelay = TimeSpan.FromSeconds(2);
        lesson.Teacher.OpenBoard();
        await lesson.UntilAsync(() => lesson.Log.IndexOf("board open") >= 0 && lesson.Key.WatchEscape);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => !lesson.Key.WatchEscape);
        lesson.Time.Advance(TimeSpan.FromSeconds(5));
        await Lesson.SettleAsync();
        Assert.False(lesson.Board.IsOpen);
        Assert.Equal(TeacherState.Idle, lesson.Teacher.View.State);
    }

    [Fact]
    public async Task Without_sound_the_sentences_are_shown_and_the_writing_goes_on()
    {
        await using var lesson = new Lesson(new() { Age = AgeBand.Adult, Muted = true });
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);
        Assert.Equal(("One.", false), (lesson.Teacher.View.Caption?.Text, lesson.Teacher.View.Caption?.IsSpoken));
        await lesson.RunUntilIdleAsync();
        Assert.Equal([new(true, Deep), new(false, "One.")], lesson.Board.Sight.Talk);
    }

    [Fact]
    public async Task Letting_go_leaves_nothing_of_the_board()
    {
        await using var lesson = new Lesson();
        lesson.Board.Length = TimeSpan.FromSeconds(30);
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Cells]));
        lesson.Tutor.Answers.Enqueue(new([Small]));
        lesson.Teacher.Ask(Deep);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("write") >= 0);

        // Whoever waits for it can delete everything then, and nothing comes after.
        await lesson.Teacher.LetGoAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal((false, TeacherState.Idle), (lesson.Board.IsOpen, lesson.Teacher.View.State));
        Assert.Equal((0, 0, false), (lesson.Board.Sight.Blocks.Count, lesson.Board.Sight.Talk.Count, lesson.Board.CanKeepScreen));
        lesson.Teacher.Retry();
        lesson.Teacher.GoDeeper();
        await Lesson.SettleAsync();
        Assert.Single(lesson.Tutor.Questions);

        // Also when it was closed before.
        await lesson.OpenBoardAsync();
        lesson.Board.Close();
        await lesson.Teacher.LetGoAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal((0, 0), (lesson.Board.Sight.Blocks.Count, lesson.Board.Sight.Talk.Count));
        Assert.False(lesson.Board.IsOpen);
    }
}
