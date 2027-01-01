using Sarv.Core.Listening;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public sealed class FirstStartLogicTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Sarv.Shell.Tests", Guid.NewGuid().ToString("N"));
    private readonly FakeSettings _store = new(new());

    public FirstStartLogicTests() => ResourceFile.Use();

    private SarvFolders Folders => new(_folder, _folder);

    private SettingsLogic Settings => new(_store, new FakeSecretStore(), new FakeAiChecks(), Folders);

    private FirstStartLogic Start(bool asksForAge = true) => new(Settings, asksForAge);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(TalkKeyEvent.Started, TeacherState.Listening, nameof(Text.KeysHeld))]
    [InlineData(TalkKeyEvent.Released, TeacherState.Listening, nameof(Text.KeysWork))]
    [InlineData(TalkKeyEvent.Released, TeacherState.Problem, nameof(Text.TryTheKeys))]
    public void Trying_the_keys_is_a_success_only_when_Sarv_could_listen(TalkKeyEvent e, TeacherState state, string said) =>
        Assert.Equal(said, FirstStartLogic.AfterTrying(e, state).ToString());

    [Fact]
    public void It_asks_one_thing_after_another()
    {
        var first = Start();
        var seen = new List<FirstStep>();
        while (first.Step is { } step)
        {
            seen.Add(step);
            if (step == FirstStep.Who)
            {
                Settings.SetAge(AgeBand.Adult);
            }

            first.Next();
        }

        Assert.Equal([FirstStep.Who, FirstStep.Level, FirstStep.Ai, FirstStep.Microphone, FirstStep.Shortcut, FirstStep.Ready], seen);
    }

    [Fact]
    public async Task Without_the_age_question_it_is_an_adults_from_the_first_card_on()
    {
        var first = Start(asksForAge: false);
        Assert.Equal(new(), _store.Current);
        Assert.False(first.CanGoBack);
        Assert.True(first.CanGoOn);
        var seen = new List<FirstStep>();
        while (first.Step is { } step)
        {
            seen.Add(step);
            first.Next();
            Assert.Equal(AgeBand.Adult, _store.Current.Age);
        }

        Assert.Equal([FirstStep.Level, FirstStep.Ai, FirstStep.Microphone, FirstStep.Shortcut, FirstStep.Ready], seen);
        Assert.Null(Start(asksForAge: false).Step);
        var (_, tutor, _) = await Ask(null);
        Assert.Single(tutor.Questions);

        // As after "Delete everything".
        _store.Save(new());
        Assert.Equal(FirstStep.Level, Start(asksForAge: false).Step);
    }

    [Fact]
    public void It_does_not_go_on_before_it_knows_who_uses_it()
    {
        var first = Start();
        Assert.False(first.CanGoOn);
        first.Next();
        Assert.Equal(FirstStep.Who, first.Step);
        Settings.SetAge(AgeBand.Under13);
        Assert.True(first.CanGoOn);
    }

    [Fact]
    public void It_can_be_left_and_goes_on_there_the_next_time()
    {
        Settings.SetAge(AgeBand.Adult);
        var first = Start();
        while (first.Step != FirstStep.Microphone)
        {
            first.Next();
        }

        Assert.Equal(FirstStep.Microphone, Start().Step);
    }

    [Fact]
    public void It_can_go_back_except_from_the_last_card()
    {
        var first = Start();
        Settings.SetAge(AgeBand.Adult);
        Assert.False(first.CanGoBack);
        first.Next();
        first.Back();
        Assert.Equal(FirstStep.Who, first.Step);
        while (first.Step != FirstStep.Ready)
        {
            first.Next();
        }

        Assert.False(first.CanGoBack);
    }

    [Fact]
    public void Once_over_it_never_comes_again()
    {
        Settings.SetAge(AgeBand.Adult);
        var first = Start();
        while (first.Step is not null)
        {
            first.Next();
        }

        Assert.Null(Start().Step);
    }

    [Fact]
    public void Settings_without_an_age_start_it_from_the_beginning_whatever_the_progress_says()
    {
        Settings.SetAge(AgeBand.Adult);
        var first = Start();
        while (first.Step is not null)
        {
            first.Next();
        }

        _store.Save(new());
        Assert.Equal(FirstStep.Who, Start().Step);
    }

    [Fact]
    public void Progress_that_cannot_be_read_goes_on_after_the_age()
    {
        Settings.SetAge(AgeBand.Adult);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Folders.FirstStart, "??");
        Assert.Equal(FirstStep.Level, Start().Step);
    }

    [Fact]
    public void Starting_with_Windows_is_off_until_the_last_card_and_the_students_no_stays()
    {
        Settings.SetAge(AgeBand.Adult);
        var first = Start();
        while (first.Step != FirstStep.Ready)
        {
            Assert.False(_store.Current.StartWithWindows);
            first.Next();
        }

        Assert.True(_store.Current.StartWithWindows);
        Settings.Change(s => s with { StartWithWindows = false });
        Assert.Equal(FirstStep.Ready, Start().Step);
        first.Next();
        Assert.False(_store.Current.StartWithWindows);
    }

    [Theory]
    [InlineData(AgeBand.NotAsked, "claude-code", false)]
    [InlineData(AgeBand.NotAsked, "api", false)]
    [InlineData(AgeBand.Under13, "claude-code", false)]
    [InlineData(AgeBand.From13To17, "claude-code", false)]
    [InlineData(AgeBand.Under13, "api", true)]
    [InlineData(AgeBand.Adult, "claude-code", true)]
    public async Task A_question_reaches_only_an_AI_that_the_age_allows(AgeBand age, string connection, bool reaches)
    {
        _store.Save(new() { Age = age, Quick = new(connection, "m") });
        var (view, tutor, _) = await Ask(null);
        Assert.Equal(reaches ? 1 : 0, tutor.Questions.Count);
        Assert.Equal(reaches ? null : TeacherProblem.AiNotConnected, view.Problem);
    }

    [Fact]
    public async Task Trying_out_the_keys_asks_no_AI()
    {
        _store.Save(new() { Age = AgeBand.Adult });
        var (_, tutor, _) = await Ask(gate => gate.IsTryingOut = true);
        Assert.Empty(tutor.Questions);
    }

    [Fact]
    public async Task Nothing_is_prepared_with_an_AI_before_the_age_is_known()
    {
        var log = new CallLog();
        await using var gate = new TutorGate(new FakeTutor(TimeProvider.System, log), _store);
        await gate.PrepareAsync(false, TestContext.Current.CancellationToken);
        Assert.Empty(log.Calls);
        Settings.SetAge(AgeBand.Adult);
        await gate.PrepareAsync(false, TestContext.Current.CancellationToken);
        Assert.NotEmpty(log.Calls);
    }

    /// <summary>The AI for the board may be another one, which this age does not allow, or the only one that it does.</summary>
    [Theory]
    [InlineData("codex", "claude-code", false)]
    [InlineData("claude-code", "codex", true)]
    [InlineData("codex", null, true)]
    public async Task The_board_has_a_gate_of_its_own(string quick, string? deep, bool reaches)
    {
        _store.Save(new() { Age = AgeBand.From13To17, Quick = new(quick, "m"), Deep = deep is null ? null : new(deep, "m") });
        var log = new CallLog();
        await using var gate = new TutorGate(new FakeTutor(TimeProvider.System, log), _store);
        await gate.PrepareAsync(true, TestContext.Current.CancellationToken);
        Assert.Equal(reaches ? 1 : 0, log.Calls.Count);
    }

    /// <summary>A real teacher, so that this holds for the way questions really take.</summary>
    private async Task<(TeacherView End, FakeTutor Tutor, TutorGate Gate)> Ask(Action<TutorGate>? prepare)
    {
        var time = TimeProvider.System;
        using var stage = new FakeDrawingStage(time) { Length = TimeSpan.FromMilliseconds(5) };
        using var speaker = new FakeSpeaker(time) { Length = TimeSpan.FromMilliseconds(5) };
        var tutor = new FakeTutor(time);
        var gate = new TutorGate(tutor, _store);
        prepare?.Invoke(gate);
        await using var teacher = new Teacher(new(
            new FakeTalkKey(), new FakeMicrophone(time), new FakeRecognizer(time), new FakeScreenReader(), new FakeElementFinder(),
            speaker, stage, new FakeBoardStage(time), gate, _store, time));
        var end = new TaskCompletionSource<TeacherView>();
        teacher.Changed += v => _ = v.State is TeacherState.Idle or TeacherState.Problem && end.TrySetResult(v);
        teacher.Ask("What is this?");
        return (await end.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), tutor, gate);
    }
}
