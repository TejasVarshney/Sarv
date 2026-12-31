using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;

namespace Sarv.Core.Tests.Teaching;

public class TeacherProblemTests
{
    private static readonly Circle Nucleus = Lesson.Nucleus;
    private static readonly Box Wall = Lesson.Wall;

    [Fact]
    public async Task Still_thinking_after_5_s_and_too_slow_after_45()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("Late.")]) { BeforeFirst = TimeSpan.FromMinutes(5) });
        lesson.Teacher.Ask("What?");
        await lesson.UntilAsync(() => lesson.Log.IndexOf("ask") >= 0);

        lesson.Time.Advance(TimeSpan.FromSeconds(4.9));
        await Lesson.SettleAsync();
        Assert.Equal(TeacherState.Thinking, lesson.Teacher.View.State);
        lesson.Time.Advance(TimeSpan.FromSeconds(0.2));
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.StillThinking);
        lesson.Time.Advance(TimeSpan.FromSeconds(39.8));
        await Lesson.SettleAsync();
        Assert.Equal(TeacherState.StillThinking, lesson.Teacher.View.State);
        lesson.Time.Advance(TimeSpan.FromSeconds(0.2));
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal((TeacherProblem.TooSlow, true), (lesson.Teacher.View.Problem!.Value, lesson.Teacher.View.CanRetry));

        lesson.Tutor.Answers.Enqueue(new([new Say("Quick.")]));
        lesson.Teacher.Retry();
        await lesson.RunUntilIdleAsync();
        Assert.Equal(["What?", "What?"], lesson.Tutor.Questions.Select(q => q.Text));
        Assert.Equal(1, lesson.Log.Count("say Quick."));
    }

    [Fact]
    public async Task An_answer_that_breaks_off_offers_to_continue()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One."), Nucleus], new AiException(AiFailure.Offline, "gone")));
        lesson.Teacher.Ask("What?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);

        Assert.Equal((TeacherProblem.CutShort, true), (lesson.Teacher.View.Problem!.Value, lesson.Teacher.View.CanContinue));
        lesson.InOrder("said One.", "end");
        Assert.Single(lesson.Stage.Items);

        lesson.Tutor.Answers.Enqueue(new([new Say("Two.")]));
        lesson.Teacher.Continue();
        await lesson.RunUntilIdleAsync();
        Assert.Equal(("What?", true), (lesson.Tutor.Questions[1].Text, lesson.Tutor.Questions[1].GoesOn));
        Assert.Equal(["One."], lesson.Tutor.Questions[1].HeardLast);
        Assert.Single(lesson.Tutor.Questions[1].AlreadyDrawn);
    }

    [Fact]
    public async Task An_answer_that_stalls_halfway_counts_as_cut_short()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One.")]) { BeforeEnd = TimeSpan.FromMinutes(5) });
        lesson.Teacher.Ask("What?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem, step: 500);
        Assert.Equal(TeacherProblem.CutShort, lesson.Teacher.View.Problem);
    }

    [Fact]
    public async Task Nothing_usable_is_a_problem_not_silence()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new OpenBoard(), new Box(new(9000, 9000, 5, 5), false, null, null)]));
        lesson.Teacher.Ask("What?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal(TeacherProblem.NothingUsable, lesson.Teacher.View.Problem);
        Assert.True(lesson.Teacher.View.CanRetry);
    }

    public static TheoryData<AiFailure, TeacherProblem> Failures => new()
    {
        { AiFailure.NotInstalled, TeacherProblem.AiNotConnected },
        { AiFailure.SignedOut, TeacherProblem.AiSignedOut },
        { AiFailure.Offline, TeacherProblem.Offline },
        { AiFailure.UsageLimit, TeacherProblem.UsageLimit },
        { AiFailure.Refused, TeacherProblem.Refused },
        { AiFailure.Stopped, TeacherProblem.CutShort },
        { AiFailure.Unknown, TeacherProblem.Unknown },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Each_failure_is_said(AiFailure failure, TeacherProblem problem)
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([], new AiException(failure, "Resets at 5 pm.")));
        lesson.Teacher.Ask("What?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal((problem, "Resets at 5 pm."), (lesson.Teacher.View.Problem!.Value, lesson.Teacher.View.Detail));
    }

    [Fact]
    public async Task A_usage_limit_halfway_is_still_a_usage_limit()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([new Say("One.")], new AiException(AiFailure.UsageLimit, "Resets at 5 pm.")));
        lesson.Teacher.Ask("What?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal(TeacherProblem.UsageLimit, lesson.Teacher.View.Problem);
    }

    [Fact]
    public async Task Any_other_fault_is_said_too()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([], new InvalidOperationException("odd")));
        lesson.Teacher.Ask("What?");
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem);
        Assert.Equal((TeacherProblem.Unknown, "odd"), (lesson.Teacher.View.Problem!.Value, lesson.Teacher.View.Detail));

        lesson.Tutor.Answers.Enqueue(new([new Say("Fine.")]));
        lesson.Teacher.Ask("Again?");
        await lesson.RunUntilIdleAsync();
    }

    [Theory]
    [InlineData(MicrophoneProblem.BlockedByWindows, TeacherProblem.MicrophoneBlocked)]
    [InlineData(MicrophoneProblem.NoneConnected, TeacherProblem.NoMicrophone)]
    [InlineData(MicrophoneProblem.InUse, TeacherProblem.MicrophoneInUse)]
    public async Task A_microphone_that_cannot_be_used_opens_the_text_box(MicrophoneProblem reason, TeacherProblem problem)
    {
        await using var lesson = new Lesson();
        var wanted = 0;
        lesson.Teacher.TextBoxWanted += () => wanted++;
        lesson.Microphone.Fail = reason;
        lesson.Key.Raise(TalkKeyEvent.Started);
        await lesson.UntilAsync(() => lesson.Teacher.View.State == TeacherState.Problem && wanted == 1);
        lesson.Key.Raise(TalkKeyEvent.Released);
        await Lesson.SettleAsync();
        Assert.Equal(problem, lesson.Teacher.View.Problem);
        Assert.Equal(0, lesson.Log.Count("picture"));
    }

    [Fact]
    public async Task A_tap_opens_the_text_box()
    {
        await using var lesson = new Lesson();
        var wanted = 0;
        lesson.Teacher.TextBoxWanted += () => wanted++;
        lesson.Key.Raise(TalkKeyEvent.Tapped);
        await lesson.UntilAsync(() => wanted == 1);
    }

    [Fact]
    public async Task A_missing_speech_model_is_said()
    {
        await using var lesson = new Lesson();
        lesson.Recognizer.IsMissing = true;
        await lesson.SpeakAsync();
        await lesson.UntilAsync(() => lesson.Teacher.View.Problem == TeacherProblem.SpeechModelMissing);
        Assert.Equal(0, lesson.Log.Count("ask"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task No_picture_of_the_screen_is_said_and_Retry_asks_the_same(bool spoken)
    {
        await using var lesson = new Lesson();
        lesson.Teacher.Ask("Earlier");
        await lesson.RunUntilIdleAsync();
        lesson.Screen.IsUnavailable = true;
        if (spoken)
        {
            await lesson.SpeakAsync();
        }
        else
        {
            lesson.Teacher.Ask("What is this?");
        }

        await lesson.UntilAsync(() => lesson.Teacher.View.Problem == TeacherProblem.ScreenUnavailable);
        Assert.Single(lesson.Tutor.Questions);
        Assert.True(lesson.Teacher.View.CanRetry);

        lesson.Screen.IsUnavailable = false;
        lesson.Teacher.Retry();
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        Assert.Equal("What is this?", lesson.Tutor.Questions[1].Text);
    }

    [Fact]
    public async Task A_microphone_that_does_not_stop_is_a_problem()
    {
        await using var lesson = new Lesson();
        lesson.Microphone.NeverStops = true;
        await lesson.SpeakAsync();
        await lesson.RunAsync(() => lesson.Teacher.View.State == TeacherState.Problem, step: 500);
        Assert.Equal(TeacherProblem.Unknown, lesson.Teacher.View.Problem);
        Assert.Equal(0, lesson.Microphone.OpenRecordings);
    }

    [Fact]
    public async Task A_microphone_that_blocks_while_opening_holds_up_nothing()
    {
        await using var lesson = new Lesson();
        (lesson.Microphone.OpensLateWhateverIsAsked, lesson.Microphone.OpenDelay) = (true, TimeSpan.FromSeconds(8));
        await lesson.SpeakAsync(waitForMicrophone: false);
        await lesson.UntilAsync(() => lesson.Log.IndexOf("microphone") >= 0);
        await lesson.RunAsync(() => lesson.Teacher.View.Problem == TeacherProblem.NoMicrophone, step: 500);

        lesson.Time.Advance(TimeSpan.FromSeconds(10));
        await lesson.UntilAsync(() => lesson.Microphone.Latest is not null && lesson.Microphone.OpenRecordings == 0);
    }

    [Fact]
    public async Task A_listener_that_fails_does_not_stop_the_lesson()
    {
        await using var lesson = new Lesson();
        lesson.Teacher.Changed += _ => throw new InvalidOperationException("a fault in the island");
        await lesson.SpeakAsync();
        await lesson.RunUntilIdleAsync();
        Assert.Equal(1, lesson.Log.Count("said"));
        lesson.Teacher.Clear();
        await lesson.UntilAsync(() => lesson.Log.IndexOf("clear") >= 0);
    }

    [Fact]
    public void A_fault_while_stopping_still_turns_the_microphone_off()
    {
        var turn = new Turn(TimeProvider.System);
        var isOff = false;
        turn.OverToken.Register(() => throw new InvalidOperationException("the sound device is gone"));
        turn.WhenOver(() => throw new InvalidOperationException("another fault"));
        turn.WhenOver(() => isOff = true);
        turn.Finish();
        Assert.True(isOff);
        Assert.True(turn.IsOver);
    }

    [Fact]
    public async Task What_is_drawn_is_told_to_the_tutor_in_the_new_pictures_pixels()
    {
        await using var lesson = new Lesson();
        lesson.Tutor.Answers.Enqueue(new([Nucleus, Wall, new WrittenText("hidden", new(5, 5))]));
        lesson.Teacher.Ask("First");
        await lesson.RunUntilIdleAsync();
        lesson.Stage.Become(i => i.Command switch
        {
            Circle c => i with { Command = c.Moved(new(0, 100)) },
            Box => i with { State = DrawnState.WindowClosed },
            _ => i with { State = DrawnState.ScrolledAway },
        });

        lesson.Teacher.Ask("Second");
        await lesson.UntilAsync(() => lesson.Tutor.Questions.Count == 2);
        Assert.Equal([Nucleus with { Center = new(100, 150) }], lesson.Tutor.Questions[1].AlreadyDrawn);
    }

    [Fact]
    public async Task A_new_question_shows_hidden_drawings_again()
    {
        await using var lesson = new Lesson();
        lesson.Stage.Hidden = true;
        lesson.Teacher.Ask("What?");
        await lesson.RunUntilIdleAsync();
        Assert.False(lesson.Stage.Hidden);
    }

    [Fact]
    public async Task The_level_of_the_voice_is_passed_on()
    {
        await using var lesson = new Lesson();
        var heard = new List<float>();
        lesson.Teacher.Level += heard.Add;
        lesson.Key.Raise(TalkKeyEvent.Started);
        await lesson.UntilAsync(() =>
        {
            lesson.Microphone.Latest?.Hear(0.5f);
            return heard.Count > 0;
        });
        Assert.Equal(0.5f, heard[0]);
    }

    [Fact]
    public async Task An_empty_question_does_nothing()
    {
        await using var lesson = new Lesson();
        lesson.Teacher.Ask("  ");
        lesson.Teacher.Retry();
        lesson.Teacher.Stop();
        await Lesson.SettleAsync();
        Assert.Empty(lesson.Views);
    }

    [Fact]
    public async Task Closing_during_an_answer_ends_it()
    {
        var lesson = new Lesson();
        await lesson.StartAnswerAsync();
        await lesson.Teacher.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(1, lesson.Log.Count("silenced"));
        lesson.Key.Raise(TalkKeyEvent.Started);
        lesson.Teacher.Ask("After the end");
        await Lesson.SettleAsync();
        Assert.Equal(0, lesson.Log.Count("microphone"));
    }
}
