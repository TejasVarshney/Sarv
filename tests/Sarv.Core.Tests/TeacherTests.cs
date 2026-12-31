using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;

namespace Sarv.Core.Tests.Teaching;

public class TeacherTests
{
    private static readonly Circle Nucleus = Lesson.Nucleus;
    private static readonly Box Wall = Lesson.Wall;

    [Fact]
    public async Task Hold_speak_release_gives_a_spoken_and_drawn_answer()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Nucleus, new Say("Two."), Wall]));

        await lesson.SpeakAsync();
        await lesson.RunUntilIdleAsync();

        Assert.Equal(
            [TeacherState.Listening, TeacherState.Thinking, TeacherState.Answering, TeacherState.Idle],
            lesson.States);
        Assert.Equal(["One.", "Two."], lesson.Views.Select(v => v.Caption?.Text).OfType<string>().Distinct());

        // Twice as large on the screen, and in this order.
        lesson.InOrder("microphone", "picture", "transcribe", "begin", "ask What is this?", "say One.", """draw {"circle":[200,200,40,20]""", "said One.", "say Two.", """draw {"box":[600,200,100,100]""", "said Two.", "end");
        lesson.InOrder("prepare Two.", "say Two.");
    }

    [Fact]
    public async Task Everything_gets_ready_when_the_keys_go_down()
    {
        await using var lesson = new Lesson(new() { MicrophoneId = "headset" });
        lesson.Key.Raise(TalkKeyEvent.Pressed);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("get microphone ready headset") >= 0);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("screen prepare") >= 0 && lesson.Log.IndexOf("recognizer warm-up") >= 0 && lesson.Log.IndexOf("tutor prepare") >= 0);
        lesson.Key.Raise(TalkKeyEvent.Cancelled);
        await Lesson.SettleAsync();
        Assert.Empty(lesson.Views);
        Assert.Equal(0, lesson.Log.Count("microphone"));
        Assert.Equal(0, lesson.Microphone.OpenRecordings);
    }

    [Fact]
    public async Task Drawings_wait_for_their_sentence_and_sentences_for_the_drawings()
    {
        await using var lesson = new Lesson();
        lesson.Stage.Length = TimeSpan.FromSeconds(3);
        lesson.Tutor.Answers.Enqueue(new([Nucleus, new Say("One."), Wall, new Say("Two.")]));

        lesson.Teacher.Ask("Go");
        await lesson.RunUntilIdleAsync();

        lesson.InOrder("""draw {"circle""", "say One.", """draw {"box""", "said One.", "say Two.");
        Assert.Equal(2, lesson.Stage.Items.Count);
    }

    [Fact]
    public async Task Another_key_while_holding_cancels_silently()
    {
        await using var lesson = new Lesson();
        lesson.Key.Raise(TalkKeyEvent.Pressed);
        lesson.Key.Raise(TalkKeyEvent.Started);
        await lesson.UntilAsync(() => lesson.Microphone.OpenRecordings == 1);

        lesson.Key.Raise(TalkKeyEvent.Cancelled);

        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle && lesson.Microphone.OpenRecordings == 0);
        await Lesson.SettleAsync();
        Assert.Equal([TeacherState.Listening, TeacherState.Idle], lesson.States);
        Assert.Equal(0, lesson.Log.Count("picture"));
        Assert.Equal(0, lesson.Log.Count("ask"));
    }

    [Fact]
    public async Task Keys_for_something_else_do_not_disturb_an_answer()
    {
        await using var lesson = new Lesson();
        await lesson.StartAnswerAsync();
        lesson.Key.Raise(TalkKeyEvent.Pressed);
        lesson.Key.Raise(TalkKeyEvent.Cancelled);
        await lesson.RunUntilIdleAsync();
        Assert.Equal(0, lesson.Log.Count("silenced"));
    }

    [Theory]
    [InlineData(TalkKeyEvent.Released)]
    [InlineData(TalkKeyEvent.Cancelled)]
    public async Task Letting_go_before_the_microphone_opened_leaves_none_open(TalkKeyEvent how)
    {
        await using var lesson = new Lesson();
        lesson.Microphone.OpenDelay = TimeSpan.FromSeconds(1);
        lesson.Key.Raise(TalkKeyEvent.Started);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("microphone") >= 0);
        lesson.Key.Raise(how);
        await lesson.RunAsync(() => lesson.Teacher.View.State is TeacherState.Idle or TeacherState.Problem);
        lesson.Time.Advance(TimeSpan.FromSeconds(5));
        await Lesson.SettleAsync();
        Assert.Equal(0, lesson.Microphone.OpenRecordings);
    }

    [Fact]
    public async Task A_microphone_that_never_opens_is_a_problem()
    {
        await using var lesson = new Lesson();
        lesson.Microphone.OpenDelay = TimeSpan.FromHours(1);
        await lesson.SpeakAsync(waitForMicrophone: false);
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal(TeacherProblem.NoMicrophone, lesson.Teacher.View.Problem);
        Assert.Equal(0, lesson.Log.Count("ask"));
    }

    [Fact]
    public async Task Silence_says_so_and_sends_nothing()
    {
        await using var lesson = new Lesson();
        lesson.Recognizer.NextText = "";
        await lesson.SpeakAsync();
        await lesson.RunAsync(() => lesson.Teacher.View.Problem == TeacherProblem.NothingHeard);
        Assert.False(lesson.Teacher.View.CanRetry);
        Assert.Equal(0, lesson.Log.Count("ask"));
        Assert.Equal(0, lesson.Log.Count("begin"));
    }

    [Fact]
    public async Task Holding_again_stops_the_old_answer()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.StopDelay = TimeSpan.FromSeconds(1);
        lesson.Tutor.Answers.Enqueue(new([new Say("Old one."), Nucleus, new Say("Old two."), Wall]) { Between = TimeSpan.FromSeconds(0.2) });
        lesson.Tutor.Answers.Enqueue(new([new Say("New."), Wall]));
        lesson.Teacher.Ask("Old");
        await lesson.RunAsync(() => lesson.Log.IndexOf("draw") >= 0);

        lesson.Recognizer.NextText = "New question";
        await lesson.SpeakAsync();
        await lesson.UntilAsync(() => lesson.Log.IndexOf("silenced Old one.") >= 0);
        await lesson.RunUntilIdleAsync();

        Assert.Equal(0, lesson.Log.Count("say Old two."));
        Assert.Equal(1, lesson.Log.Count("""draw {"box"""));
        Assert.Equal(1, lesson.Log.Count("say New."));
        Assert.False(lesson.Tutor.WasAskedTwiceAtOnce);
        Assert.Equal(2, lesson.Stage.Items.Count);
        Assert.Equal(0, lesson.Stage.OpenAnswers);
    }

    [Fact]
    public async Task Escape_stops_and_keeps_the_drawings()
    {
        await using var lesson = new Lesson();
        await lesson.StartAnswerAsync();
        Assert.True(lesson.Key.WatchEscape);
        lesson.Key.Escape();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle && lesson.Log.IndexOf("silenced") >= 0);
        await lesson.UntilAsync(() => lesson.Stage.OpenAnswers == 0);
        Assert.Single(lesson.Stage.Items);
        Assert.False(lesson.Key.WatchEscape);
    }

    [Fact]
    public async Task Clear_stops_the_answer_and_removes_it()
    {
        await using var lesson = new Lesson();
        await lesson.StartAnswerAsync();
        lesson.Teacher.Clear();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle && !lesson.Stage.HasDrawings);
        lesson.Time.Advance(TimeSpan.FromSeconds(10));
        await Lesson.SettleAsync();
        Assert.False(lesson.Stage.HasDrawings);
        Assert.Equal(0, lesson.Log.Count("say Two."));
    }

    [Fact]
    public async Task Undo_during_an_answer_removes_only_that_answer()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([Wall]));
        lesson.Teacher.Ask("First");
        await lesson.RunUntilIdleAsync();
        var first = Assert.Single(lesson.Stage.Items);

        await lesson.StartAnswerAsync();
        lesson.Teacher.Undo();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle && lesson.Stage.Items.Count == 1);
        Assert.Equal(first, Assert.Single(lesson.Stage.Items));

        lesson.Teacher.Undo();
        await lesson.UntilAsync(() => !lesson.Stage.HasDrawings);
    }

    [Fact]
    public async Task Undo_while_thinking_keeps_the_earlier_answer()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([Wall]));
        lesson.Tutor.Answers.Enqueue(new([Nucleus]) { BeforeFirst = TimeSpan.FromSeconds(3) });
        lesson.Teacher.Ask("First");
        await lesson.RunUntilIdleAsync();

        lesson.Teacher.Ask("Second");
        await lesson.UntilAsync(() => lesson.Log.IndexOf("ask Second") >= 0);
        lesson.Teacher.Undo();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Single(lesson.Stage.Items);
    }

    [Theory]
    [InlineData("Clear that.", true)]
    [InlineData("clear", true)]
    [InlineData(" Clear everything! ", true)]
    [InlineData("साफ करो।", true)]
    [InlineData("साफ़ करो", true)]
    [InlineData("इसे साफ़ कर दो।", true)]
    [InlineData("Clear the screen.", true)]
    [InlineData("मिटा दो", true)]
    [InlineData("सब मिटा दो", true)]
    [InlineData("Undo", false)]
    [InlineData("undo that.", false)]
    public async Task Clear_and_undo_by_voice_ask_no_AI(string said, bool clears)
    {
        await using var lesson = new Lesson();
        lesson.Recognizer.NextText = said;
        await lesson.SpeakAsync();
        await lesson.UntilAsync(() => lesson.Log.IndexOf(clears ? "clear" : "undo") >= 0 && lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Equal(0, lesson.Log.Count("ask"));
    }

    [Fact]
    public async Task A_question_about_clearing_is_a_question()
    {
        await using var lesson = new Lesson();
        lesson.Recognizer.NextText = "Clear that up for me";
        await lesson.SpeakAsync();
        await lesson.UntilAsync(() => lesson.Log.IndexOf("ask") >= 0);
        Assert.Equal(0, lesson.Log.Count("clear"));
    }

    [Fact]
    public async Task A_shape_snaps_to_its_target()
    {
        await using var lesson = new Lesson();
        lesson.Elements.Elements["Save"] = new(410, 205, 60, 24);
        lesson.Tutor.Answers.Enqueue(new([new Box(new(200, 100, 40, 20), false, null, "Save"), new Underline(new(200, 110), new(230, 110), "Save"), new Circle(new(215, 110), 10, 10, null, "Save")]));
        lesson.Teacher.Ask("Where?");
        await lesson.RunUntilIdleAsync();

        var drawn = lesson.Stage.Items.Select(i => i.Command).ToList();
        Assert.Equal(new RectD(410, 205, 60, 24), Assert.IsType<Box>(drawn[0]).Rect);
        Assert.Equal(new Underline(new(410, 229), new(470, 229), "Save"), drawn[1]);
        var circle = Assert.IsType<Circle>(drawn[2]);
        Assert.Equal(new Pt(440, 217), circle.Center);
        Assert.InRange(circle.Rx, 30, 45);
        Assert.InRange(circle.Ry, 12, 25);
    }

    [Theory]
    [InlineData(900, true)]
    [InlineData(410, false)]
    public async Task A_target_far_away_or_on_a_page_that_moved_is_ignored(double x, bool unmoved)
    {
        await using var lesson = new Lesson();
        lesson.Stage.Unmoved = unmoved;
        lesson.Elements.Elements["Save"] = new(x, 205, 60, 24);
        lesson.Tutor.Answers.Enqueue(new([new Box(new(200, 100, 40, 20), false, null, "Save")]));
        lesson.Teacher.Ask("Where?");
        await lesson.RunUntilIdleAsync();
        Assert.Equal(new RectD(400, 200, 80, 40), Assert.IsType<Box>(Assert.Single(lesson.Stage.Items).Command).Rect);
    }

    [Theory]
    [InlineData(true, true, "This is the nucleus.", false)]
    [InlineData(false, false, "यह केंद्रक है।", false)]
    [InlineData(false, false, "This is it.", true)]
    public async Task Without_sound_the_answer_goes_on_with_captions(bool muted, bool hindiVoice, string text, bool broken)
    {
        await using var lesson = new Lesson(new() { Age = AgeBand.Adult, Muted = muted });
        lesson.Speaker.HasHindiVoice = hindiVoice;
        lesson.Speaker.IsBroken = broken;
        lesson.Tutor.Answers.Enqueue(new([new Say(text), Nucleus]));
        lesson.Teacher.Ask("What?");
        await lesson.UntilAsync(() => lesson.Teacher.View.Caption?.Text == text);

        Assert.False(lesson.Teacher.View.Caption!.IsSpoken);
        await lesson.UntilAsync(() => lesson.Stage.HasDrawings);
        lesson.Time.Advance(TimeSpan.FromSeconds(1.4));
        await Lesson.SettleAsync();
        Assert.Equal(TeacherState.Answering, lesson.Teacher.View.State);
        lesson.Time.Advance(TimeSpan.FromSeconds(0.2));
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        Assert.Equal(0, lesson.Log.Count("say"));
    }

    [Fact]
    public async Task Muting_halfway_silences_the_sentence_and_shows_the_rest()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), new Say("Two."), new Say("Three.")]));
        lesson.Teacher.Ask("What?");
        await lesson.UntilAsync(() => lesson.Log.IndexOf("say One.") >= 0 && lesson.Log.IndexOf("prepare Three.") >= 0);
        Assert.True(lesson.Teacher.View.Caption!.IsSpoken);

        lesson.Settings.Save(lesson.Settings.Current with { Muted = true });
        await lesson.UntilAsync(() => lesson.Log.IndexOf("silenced One.") >= 0 && lesson.Teacher.View.Caption is { Text: "One.", IsSpoken: false });
        await lesson.RunAsync(() => lesson.Teacher.View.Caption?.Text == "Two.");
        Assert.Equal(0, lesson.Log.Count("say Two."));

        lesson.Settings.Save(lesson.Settings.Current with { Muted = false });
        await lesson.RunUntilIdleAsync();
        Assert.Equal(1, lesson.Log.Count("say Three."));
        Assert.Equal(0, lesson.Speaker.OpenSentences);
    }

    [Fact]
    public async Task Interrupting_leaves_no_sentence_in_memory_and_tells_what_was_heard()
    {
        await using var lesson = new Lesson();
        await lesson.StartAnswerAsync();
        await lesson.UntilAsync(() => lesson.Log.IndexOf("prepare Two.") >= 0);
        lesson.Teacher.Stop();
        await lesson.UntilAsync(() => lesson.Speaker.OpenSentences == 0);

        lesson.Teacher.Ask("Next");
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        Assert.Empty(lesson.Tutor.Questions[0].HeardLast);
        Assert.Equal(["One."], lesson.Tutor.Questions[1].HeardLast);
    }

    [Fact]
    public async Task A_question_that_never_reached_the_AI_does_not_change_what_was_heard()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), new Say("Two.")]));
        lesson.Teacher.Ask("First");
        await lesson.RunUntilIdleAsync();

        lesson.Screen.IsUnavailable = true;
        lesson.Teacher.Ask("Second");
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        lesson.Screen.IsUnavailable = false;
        lesson.Teacher.Ask("Third");
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        Assert.Equal(["One.", "Two."], lesson.Tutor.Questions[1].HeardLast);
    }

    [Fact]
    public async Task Retrying_a_Continue_that_failed_still_says_where_to_go_on()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One.")]));
        lesson.Tutor.Answers.Enqueue(new([], new InvalidOperationException("the connection dropped")));
        lesson.Tutor.Answers.Enqueue(new([new Say("Two.")]));
        lesson.Teacher.Ask("What?");
        await lesson.RunUntilIdleAsync();

        lesson.Teacher.Continue();
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        lesson.Teacher.Retry();
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 3);
        Assert.True(lesson.Tutor.Questions[2].GoesOn);
        Assert.Equal(["One."], lesson.Tutor.Questions[2].HeardLast);

        // Once more was heard, that is what counts.
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Idle);
        lesson.Teacher.Ask("Next");
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 4);
        Assert.Equal(["Two."], lesson.Tutor.Questions[3].HeardLast);
    }

    [Fact]
    public async Task A_drawing_that_fails_does_not_end_the_answer()
    {
        await using var lesson = new Lesson();
        lesson.Stage.FailOnce = true;
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Nucleus, Wall]));
        lesson.Teacher.Ask("What?");
        await lesson.RunUntilIdleAsync();
        Assert.IsType<Box>(Assert.Single(lesson.Stage.Items).Command);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_loudspeaker_gets_ready_while_the_AI_thinks_unless_it_is_muted(bool muted)
    {
        await using var lesson = new Lesson(new() { Muted = muted });
        lesson.Tutor.Answers.Enqueue(new([new Say("One.")]) { BeforeFirst = TimeSpan.FromSeconds(2) });
        lesson.Teacher.Ask("What?");
        await lesson.UntilAsync(() => lesson.Log.IndexOf("ask What?") >= 0);
        Assert.Equal(muted ? 0 : 1, lesson.Log.Count("get speaker ready"));
    }
}
