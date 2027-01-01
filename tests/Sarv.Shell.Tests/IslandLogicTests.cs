using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class IslandLogicTests
{
    private static readonly TeacherView Idle = new(TeacherState.Idle);
    private static readonly Caption Spoken = new("The nucleus holds the DNA.", true, TimeSpan.FromSeconds(2));
    private static readonly Caption Silent = new("केंद्रक में DNA होता है।", false, TimeSpan.FromSeconds(2));

    public IslandLogicTests() => ResourceFile.Use();

    private static IslandView Show(
        TeacherView teacher, bool hasDrawings = false, bool hidden = false, bool open = false, bool fullScreen = false, SarvSettings? settings = null,
        bool onBoard = false) =>
        IslandLogic.Show(teacher, hasDrawings, hidden, open, fullScreen, settings ?? new(), onBoard: onBoard);

    private static IslandAction[] Buttons(IslandView view) => [.. view.Buttons.Select(b => b.Action)];

    private static TeacherView Problem(TeacherProblem problem, string? detail = null, bool canRetry = true, bool canContinue = false) =>
        new(TeacherState.Problem, Problem: problem, Detail: detail, CanRetry: canRetry, CanContinue: canContinue);

    [Fact]
    public void Idle_is_a_small_dot()
    {
        var view = Show(Idle);
        Assert.Equal((IslandKind.Dot, null, false), (view.Kind, view.Text, view.HasTextBox));
        Assert.Empty(view.Buttons);
    }

    [Fact]
    public void Drawings_can_be_cleared_undone_hidden_and_saved()
    {
        var view = Show(Idle, hasDrawings: true);
        Assert.Equal(IslandKind.Drawings, view.Kind);
        Assert.Equal([IslandAction.Clear, IslandAction.Undo, IslandAction.Hide, IslandAction.Save], Buttons(view));
    }

    [Fact]
    public void Hidden_drawings_can_be_shown_again() =>
        Assert.Equal(
            [IslandAction.Clear, IslandAction.Undo, IslandAction.Show, IslandAction.Save],
            Buttons(Show(Idle, hasDrawings: true, hidden: true)));

    [Fact]
    public void Open_it_leads_to_the_board()
    {
        Assert.Equal([IslandAction.Board, IslandAction.Boards, IslandAction.Settings], Buttons(Show(Idle, open: true)));
        Assert.Equal(["Board", "Boards", "Settings"], Show(Idle, open: true).Buttons.Select(b => b.Label));
    }

    /// <summary>Hide and Save are for the drawings on the screen, which nobody sees now.</summary>
    [Fact]
    public void Over_the_board_its_buttons_are_for_the_board()
    {
        Assert.Equal(IslandKind.Dot, Show(Idle, onBoard: true).Kind);
        Assert.Equal([IslandAction.Clear, IslandAction.Undo], Buttons(Show(Idle, hasDrawings: true, hidden: true, onBoard: true)));
        Assert.Equal([IslandAction.Clear, IslandAction.Undo, IslandAction.Settings], Buttons(Show(Idle, hasDrawings: true, hidden: true, open: true, onBoard: true)));
        Assert.Equal([IslandAction.Settings], Buttons(Show(Idle, open: true, onBoard: true)));
    }

    [Fact]
    public void An_offer_of_the_board_can_be_taken_or_sent_away()
    {
        var offer = Idle with { OffersBoard = true };
        var alone = Show(offer);
        Assert.Equal([IslandAction.GoDeeper, IslandAction.Dismiss], Buttons(alone));
        Assert.Equal("Go deeper", alone.Buttons[0].Label);
        Assert.Equal(
            [IslandAction.Clear, IslandAction.Undo, IslandAction.Hide, IslandAction.Save, IslandAction.GoDeeper], Buttons(Show(offer, hasDrawings: true)));
        Assert.Equal([IslandAction.GoDeeper, IslandAction.Board, IslandAction.Boards, IslandAction.Settings], Buttons(Show(offer, open: true)));
    }

    [Fact]
    public void A_board_that_did_not_open_can_be_tried_again()
    {
        var view = Show(Problem(TeacherProblem.BoardUnavailable));
        Assert.Equal("The board didn't open", view.Text);
        Assert.Equal([IslandAction.Retry, IslandAction.Dismiss], Buttons(view));
    }

    [Fact]
    public void Saved_is_said_with_a_way_there_and_goes_by_itself()
    {
        var view = IslandLogic.Show(Idle, hasDrawings: true, hidden: false, open: true, fullScreen: false, new(), notice: new("Saved", CanShowFile: true));
        Assert.Equal((IslandKind.Notice, "Saved", TimeSpan.FromSeconds(8)), (view.Kind, view.Text, view.GoesAwayAfter));
        Assert.Equal([IslandAction.ShowInFolder], Buttons(view));
        Assert.Empty(Buttons(IslandLogic.Show(Idle, true, false, false, false, new(), notice: new("The disk is full.", CanShowFile: false))));
    }

    [Fact]
    public void Whoever_types_or_asks_sees_that_and_not_the_note()
    {
        var note = new IslandNotice("Saved", CanShowFile: true);
        Assert.Equal(IslandKind.Open, IslandLogic.Show(Idle, true, false, true, false, new(), typing: true, note).Kind);
        Assert.Equal(IslandKind.Thinking, IslandLogic.Show(new(TeacherState.Thinking), true, false, false, false, new(), notice: note).Kind);
    }

    [Fact]
    public void Listening_shows_the_students_voice()
    {
        var view = Show(new(TeacherState.Listening), hasDrawings: true);
        Assert.Equal((IslandKind.Listening, "Listening"), (view.Kind, view.Text));
    }

    [Theory]
    [InlineData(TeacherState.Thinking, "Thinking")]
    [InlineData(TeacherState.StillThinking, "Still thinking")]
    public void Thinking_can_be_stopped(TeacherState state, string text)
    {
        var view = Show(new(state));
        Assert.Equal((IslandKind.Thinking, text), (view.Kind, view.Text));
        Assert.Equal([IslandAction.Stop], Buttons(view));
    }

    [Fact]
    public void An_answer_shows_its_sentence_with_Stop_and_Clear()
    {
        var view = Show(new(TeacherState.Answering, Spoken));
        Assert.Equal((IslandKind.Caption, Spoken), (view.Kind, view.Caption));
        Assert.Equal([IslandAction.Stop, IslandAction.Clear], Buttons(view));
    }

    [Fact]
    public void Drawing_before_the_first_sentence_is_said_so()
    {
        var view = Show(new(TeacherState.Answering));
        Assert.Equal((IslandKind.Thinking, "Drawing"), (view.Kind, view.Text));
        Assert.Equal([IslandAction.Stop, IslandAction.Clear], Buttons(view));
    }

    [Fact]
    public void Captions_off_shows_the_waveform_of_speaking_instead()
    {
        var view = Show(new(TeacherState.Answering, Spoken), settings: new() { Captions = false });
        Assert.Equal((IslandKind.Speaking, null), (view.Kind, view.Caption));
        Assert.Equal([IslandAction.Stop, IslandAction.Clear], Buttons(view));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_sentence_without_sound_is_always_shown(bool captions)
    {
        var view = Show(new(TeacherState.Answering, Silent), settings: new() { Captions = captions });
        Assert.Equal((IslandKind.Caption, Silent), (view.Kind, view.Caption));
    }

    [Fact]
    public void Open_has_a_text_box_and_settings()
    {
        var view = Show(Idle, open: true);
        Assert.Equal((IslandKind.Open, true), (view.Kind, view.HasTextBox));
        Assert.Equal([IslandAction.Board, IslandAction.Boards, IslandAction.Settings], Buttons(view));
    }

    [Fact]
    public void Open_keeps_the_drawings_buttons_within_reach() =>
        Assert.Equal(
            [IslandAction.Clear, IslandAction.Undo, IslandAction.Hide, IslandAction.Save, IslandAction.Board, IslandAction.Boards, IslandAction.Settings],
            Buttons(Show(Idle, hasDrawings: true, open: true)));

    [Theory]
    [InlineData(TeacherState.Listening, IslandKind.Listening)]
    [InlineData(TeacherState.Thinking, IslandKind.Thinking)]
    [InlineData(TeacherState.Answering, IslandKind.Caption)]
    public void What_the_teacher_does_comes_before_the_open_island(TeacherState state, IslandKind kind) =>
        Assert.Equal(kind, Show(new(state, state == TeacherState.Answering ? Spoken : null), open: true).Kind);

    [Fact]
    public void A_full_screen_app_leaves_a_thin_line()
    {
        Assert.Equal(IslandKind.Line, Show(Idle, fullScreen: true).Kind);
        Assert.Equal(IslandKind.Line, Show(Idle, hasDrawings: true, fullScreen: true).Kind);
    }

    [Fact]
    public void In_a_full_screen_app_the_key_and_a_click_still_work()
    {
        Assert.Equal(IslandKind.Listening, Show(new(TeacherState.Listening), fullScreen: true).Kind);
        Assert.Equal(IslandKind.Problem, Show(Problem(TeacherProblem.Offline), fullScreen: true).Kind);
        Assert.Equal(IslandKind.Open, Show(Idle, open: true, fullScreen: true).Kind);
    }

    /// <summary>The buttons are those of the problem itself; one to close it comes last when it has any.</summary>
    [Theory]
    [InlineData(TeacherProblem.NothingHeard, "I didn't catch that", false)]
    [InlineData(TeacherProblem.AiNotConnected, "Your AI isn't connected", false, IslandAction.Connect)]
    [InlineData(TeacherProblem.AiSignedOut, "Your AI isn't connected", false, IslandAction.Connect)]
    [InlineData(TeacherProblem.Offline, "No internet connection", false, IslandAction.Retry)]
    [InlineData(TeacherProblem.UsageLimit, "Five-hour limit reached. Resets at 3 pm.", false, IslandAction.SwitchAi)]
    [InlineData(TeacherProblem.Refused, "The AI won't answer this one", false)]
    [InlineData(TeacherProblem.NothingUsable, "That answer didn't come out right", false, IslandAction.Retry)]
    [InlineData(TeacherProblem.TooSlow, "This is taking too long", false, IslandAction.Retry)]
    [InlineData(TeacherProblem.NoMicrophone, "No microphone found", true)]
    [InlineData(TeacherProblem.MicrophoneInUse, "Another app is using the microphone", true)]
    [InlineData(TeacherProblem.MicrophoneBlocked, "Windows is blocking the microphone", true, IslandAction.AllowMicrophone)]
    [InlineData(TeacherProblem.SpeechModelMissing, "Speech isn't set up yet", false, IslandAction.SetUpSpeech)]
    [InlineData(TeacherProblem.ScreenUnavailable, "I can't see the screen right now", false, IslandAction.Retry)]
    [InlineData(TeacherProblem.Unknown, "Something went wrong", false, IslandAction.Retry, IslandAction.More)]
    public void Each_problem_has_its_message_and_its_way_out(TeacherProblem problem, string text, bool textBox, params IslandAction[] buttons)
    {
        var view = Show(Problem(problem, "Five-hour limit reached. Resets at 3 pm."));
        Assert.Equal((IslandKind.Problem, text, textBox), (view.Kind, view.Text, view.HasTextBox));
        Assert.Equal(buttons.Length == 0 ? [] : [.. buttons, IslandAction.Dismiss], Buttons(view));
    }

    [Fact]
    public void An_answer_that_stopped_halfway_can_go_on()
    {
        var view = Show(Problem(TeacherProblem.CutShort, canContinue: true));
        Assert.Equal("The answer stopped halfway", view.Text);
        Assert.Equal([IslandAction.Continue, IslandAction.Dismiss], Buttons(view));
    }

    [Fact]
    public void An_answer_that_stopped_before_anything_came_can_only_be_asked_again() =>
        Assert.Equal([IslandAction.Retry, IslandAction.Dismiss], Buttons(Show(Problem(TeacherProblem.CutShort))));

    [Fact]
    public void Nothing_offers_to_try_again_when_there_is_no_question_to_repeat()
    {
        foreach (var problem in Enum.GetValues<TeacherProblem>())
        {
            Assert.DoesNotContain(IslandAction.Retry, Buttons(Show(Problem(problem, "x", canRetry: false))));
        }
    }

    [Fact]
    public void What_went_wrong_is_behind_More_and_only_there()
    {
        Assert.Equal("Broken pipe", Show(Problem(TeacherProblem.Unknown, "Broken pipe")).Detail);
        Assert.DoesNotContain(IslandAction.More, Buttons(Show(Problem(TeacherProblem.Unknown))));
        Assert.Null(Show(Problem(TeacherProblem.Offline, "ECONNRESET")).Detail);
    }

    [Fact]
    public void A_usage_limit_without_words_of_the_provider_is_still_said() =>
        Assert.False(string.IsNullOrWhiteSpace(Show(Problem(TeacherProblem.UsageLimit)).Text));

    [Fact]
    public void Problems_go_away_after_8_s_unless_they_have_a_button()
    {
        foreach (var problem in Enum.GetValues<TeacherProblem>())
        {
            var view = Show(Problem(problem, "x"));
            Assert.Equal(view.Buttons.Count == 0 ? TimeSpan.FromSeconds(8) : null, view.GoesAwayAfter);
        }

        Assert.Null(Show(Idle, hasDrawings: true).GoesAwayAfter);
    }

    /// <summary>The island builds itself anew for each view, so it must know when nothing changed.</summary>
    [Fact]
    public void Two_views_that_look_the_same_are_equal()
    {
        Assert.Equal(Show(Idle, hasDrawings: true), Show(Idle, hasDrawings: true));
        Assert.NotEqual(Show(Idle, hasDrawings: true), Show(Idle, hasDrawings: true, hidden: true));
        Assert.NotEqual(Show(new(TeacherState.Thinking)), Show(new(TeacherState.StillThinking)));
    }

    [Fact]
    public void A_screen_reader_says_what_changed_but_never_talks_over_the_student_or_Sarv()
    {
        Assert.Equal("Thinking", Show(new(TeacherState.Thinking)).Announcement);
        Assert.Equal("No internet connection", Show(Problem(TeacherProblem.Offline)).Announcement);
        Assert.Equal(Silent.Text, Show(new(TeacherState.Answering, Silent)).Announcement);
        Assert.Null(Show(new(TeacherState.Listening)).Announcement);
        Assert.Null(Show(new(TeacherState.Answering, Spoken)).Announcement);
        Assert.Null(Show(Idle).Announcement);
    }
}
