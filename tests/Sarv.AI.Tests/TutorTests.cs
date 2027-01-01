using System.Runtime.CompilerServices;
using Sarv.AI.Tutoring;
using Sarv.Core.Ai;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;

namespace Sarv.AI.Tests;

public sealed class TutorTests : IAsyncDisposable
{
    private readonly FakeSettings _settings = new();
    private readonly FakeConnection _claude = new(ConnectionIds.ClaudeCode);
    private readonly FakeConnection _codex = new(ConnectionIds.Codex);
    private readonly FakeConnection _api = new(ConnectionIds.Api);
    private readonly FakeScreenReader _screen = new();
    private readonly FakeDrawingStage _stage = new(TimeProvider.System) { Length = TimeSpan.FromMilliseconds(5) };
    private readonly List<string> _log = [];
    private readonly Tutor _tutor;

    public TutorTests() => _tutor = new([_claude, _codex, _api], _settings, _log.Add);

    private static CancellationToken Now => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _tutor.DisposeAsync();

    [Fact]
    public async Task Commands_come_while_the_answer_is_still_being_given()
    {
        var more = new TaskCompletionSource();
        _claude.Replies.Enqueue(new("{\"say\":\"One", " \"}\n{\"circ") { Wait = more.Task, After = ["le\":[1,2,3,4]}"] });
        await using var answer = _tutor.AskAsync(Q("What is it?"), Now).GetAsyncEnumerator(Now);
        Assert.True(await answer.MoveNextAsync());
        Assert.Equal(new Say("One "), answer.Current);
        more.SetResult();
        Assert.True(await answer.MoveNextAsync());
        Assert.IsType<Circle>(answer.Current);
        Assert.False(await answer.MoveNextAsync());
    }

    [Fact]
    public async Task What_is_forgotten_is_never_sent_again()
    {
        await Ask("What is a volcano?");
        await _tutor.ForgetAsync(Now);
        await Ask("What is a river?");
        Assert.Equal(2, _claude.Talks.Count);
        Assert.Equal("What is a river?", Assert.Single(_claude.Talks[1].Turns).Text);
    }

    /// <summary>Codex may take 20 s to get ready. Nobody who deletes everything waits that long.</summary>
    [Fact]
    public async Task Forgetting_does_not_wait_for_an_AI_that_is_still_starting()
    {
        _claude.Starting = new TaskCompletionSource().Task;
        var ready = _tutor.PrepareAsync(false, Now);
        await _tutor.ForgetAsync(Now).WaitAsync(TimeSpan.FromSeconds(5), Now);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ready);
    }

    [Fact]
    public async Task What_could_not_be_forgotten_in_time_is_still_never_sent_again()
    {
        await Ask("What is a volcano?");
        var goesOn = new TaskCompletionSource();
        _claude.Replies.Enqueue(new("{\"say\":\"It is a mountain.\"}\n") { Wait = goesOn.Task });
        var long_ = Ask("How high is it?");
        using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _tutor.ForgetAsync(limit.Token));
        goesOn.SetResult();
        await long_;

        await Ask("What is a river?");
        Assert.Equal(2, _claude.Talks.Count);
        Assert.Equal("What is a river?", Assert.Single(_claude.Talks[1].Turns).Text);
    }

    [Fact]
    public async Task The_question_goes_with_its_picture_and_the_instructions_once()
    {
        await Ask("What is it?");
        var talk = Assert.Single(_claude.Talks);
        Assert.Equal("claude-sonnet-5-6", talk.Options.Model);
        Assert.Equal(Instructions.For(_settings.Current, 1000, 500), talk.Options.Instructions);
        var turn = Assert.Single(talk.Turns);
        Assert.Equal("What is it?", turn.Text);
        Assert.Equal(1000, turn.Image!.Width);
    }

    [Theory]
    [InlineData(AgeBand.NotAsked, ConnectionIds.Api, false)]
    [InlineData(AgeBand.Under13, ConnectionIds.ClaudeCode, false)]
    [InlineData(AgeBand.Under13, ConnectionIds.Codex, false)]
    [InlineData(AgeBand.Under13, ConnectionIds.Api, true)]
    [InlineData(AgeBand.From13To17, ConnectionIds.ClaudeCode, false)]
    [InlineData(AgeBand.From13To17, ConnectionIds.Codex, true)]
    [InlineData(AgeBand.Adult, ConnectionIds.ClaudeCode, true)]
    public async Task Only_connections_allowed_at_this_age_are_used(AgeBand age, string connection, bool isAllowed)
    {
        _settings.Save(new() { Age = age, Quick = new(connection, "m") });
        if (isAllowed)
        {
            Assert.NotEmpty(await Ask("Hi?"));
            Assert.True((await _tutor.TestAsync(new(connection, "m"), Now)).Works);
            return;
        }

        var e = await Assert.ThrowsAsync<AiException>(() => Ask("Hi?"));
        Assert.Equal((AiFailure.NotInstalled, "not available for this age"), (e.Failure, e.Message));
        Assert.Equal((false, "not available for this age"), (await _tutor.TestAsync(new(connection, "m"), Now)) is var t ? (t.Works, t.Problem) : default);
        await Assert.ThrowsAsync<AiException>(() => _tutor.PrepareAsync(false, Now));
        Assert.All([_claude, _codex, _api], c => Assert.Empty(c.Talks));
    }

    /// <summary>A parent may set the age while a talk is open.</summary>
    [Fact]
    public async Task A_talk_that_the_age_no_longer_allows_is_closed()
    {
        await Ask("One?");
        _settings.Save(_settings.Current with { Age = AgeBand.Under13 });
        await Assert.ThrowsAsync<AiException>(() => Ask("Two?"));
        Assert.True(Assert.Single(_claude.Talks).IsClosed);
        Assert.Single(_claude.Talks[0].Turns);
    }

    [Fact]
    public async Task One_conversation_is_kept()
    {
        await Ask("One?");
        _settings.Save(_settings.Current with { Muted = true, PenColour = "#000000" });
        await Ask("Two?");
        Assert.Equal(["One?", "Two?"], Assert.Single(_claude.Talks).Turns.Select(t => t.Text));
    }

    public static TheoryData<SarvSettings> Changes => new(
        new SarvSettings { Age = AgeBand.Adult, Quick = new(ConnectionIds.Codex, "m") },
        new SarvSettings { Age = AgeBand.Adult, Quick = new(ConnectionIds.ClaudeCode, "claude-haiku-5-5") },
        new SarvSettings { Age = AgeBand.Adult, Level = Level.PhD },
        new SarvSettings { Age = AgeBand.Adult, Language = AnswerLanguage.Hindi });

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Another_AI_model_level_or_language_starts_a_new_one_that_gets_a_summary(SarvSettings changed)
    {
        await Ask("What is it?", "{\"say\":\"A leaf.\"}\n{\"circle\":[1,2,3,4]}\n{\"say\":\"It is green.\"}");
        _settings.Save(changed);
        await Ask("Why?", heard: ["A leaf.", "It is green."]);

        var talk = _claude.Talks.Concat(_codex.Talks).Last();
        Assert.True(_claude.Talks[0].IsClosed);
        Assert.False(talk.IsClosed);
        var text = Assert.Single(talk.Turns).Text;
        Assert.Contains("What is it?", text);
        Assert.Contains("A leaf. It is green.", text);
        Assert.DoesNotContain("circle", text);
        Assert.EndsWith("Why?", text);
    }

    [Fact]
    public async Task One_that_does_not_remember_is_replaced()
    {
        await Ask("What is it?", "{\"say\":\"A leaf.\"}");
        _claude.Talks[0].Remembers = false;
        await Ask("Why?", heard: ["A leaf."]);
        Assert.Equal(2, _claude.Talks.Count);
        Assert.Contains("A leaf.", _claude.Talks[1].Turns[0].Text);
        await Ask("And then?");
        Assert.DoesNotContain("A leaf.", _claude.Talks[1].Turns[1].Text);
    }

    /// <summary>Pictures are large, and all of them are read again with every question.</summary>
    [Fact]
    public async Task After_twelve_pictures_a_new_one_starts()
    {
        for (var i = 1; i <= 13; i++)
        {
            await Ask($"Question {i}?", $"{{\"say\":\"Answer {i}.\"}}", heard: i == 1 ? [] : [$"Answer {i - 1}."]);
        }

        Assert.Equal([12, 1], _claude.Talks.Select(t => t.Turns.Count));
        var text = _claude.Talks[1].Turns[0].Text;
        Assert.DoesNotContain("Question 4?", text);
        Assert.Contains("Question 5?", text);
        Assert.Contains("Answer 12.", text);
    }

    [Fact]
    public async Task It_gets_ready_for_the_question_after_twelve_pictures()
    {
        for (var i = 0; i < 12; i++)
        {
            await Ask("Hm?");
        }

        await _tutor.PrepareAsync(false, Now);
        Assert.Equal(2, _claude.Talks.Count);
    }

    [Fact]
    public async Task A_summary_holds_eight_short_answers_and_no_picture()
    {
        for (var i = 1; i <= 10; i++)
        {
            await Ask($"Question {i}?", $"{{\"say\":\"{i} {new string('ब', 300)}\"}}", heard: i == 1 ? [] : [$"{i - 1} {new string('ब', 300)}"]);
        }

        _settings.Save(_settings.Current with { Level = Level.College });
        await Ask("Last?", heard: [$"10 {new string('ब', 300)}"]);
        var turn = _claude.Talks[1].Turns[0];
        Assert.DoesNotContain("Question 2?", turn.Text);
        for (var i = 3; i <= 10; i++)
        {
            Assert.Contains($"Question {i}?", turn.Text);
        }

        Assert.All(turn.Text.Split('\n').Where(l => l.Contains('ब')), l => Assert.InRange(l.Count(c => c == 'ब'), 150, 200));
        Assert.DoesNotContain("base64", turn.Text);
    }

    [Fact]
    public async Task A_picture_is_sent_only_with_its_own_question()
    {
        await Ask("One?");
        _settings.Save(_settings.Current with { Level = Level.College });
        var second = Q("Two?");
        second = second with { Picture = second.Picture with { Image = new([9, 9], 1000, 500) } };
        await All(_tutor.AskAsync(second, Now));
        Assert.Equal([9, 9], Assert.Single(_claude.Talks[1].Turns).Image!.Png);
    }

    [Fact]
    public async Task What_is_drawn_already_is_sent_as_script_and_the_newest_thirty_only()
    {
        var drawn = Enumerable.Range(1, 40).Select(i => (ScriptCommand)new Circle(new(i, 2.3333333), 3, 4, $"n{i}.", null)).ToList();
        await All(_tutor.AskAsync(Q("One?") with { AlreadyDrawn = drawn }, Now));
        var text = _claude.Talks[0].Turns[0].Text;
        Assert.Contains("Already drawn:\n{\"circle\":[11,2,3,4],\"label\":\"n11.\"}\n", text);
        Assert.Contains("\"n40.\"", text);
        Assert.DoesNotContain("\"n10.\"", text);
        Assert.EndsWith("One?", text);
    }

    [Fact]
    public async Task It_goes_on_after_the_last_sentence_that_was_heard()
    {
        await Ask("पत्ता हरा क्यों है?", "{\"say\":\"पहला।\"}\n{\"say\":\"दूसरा।\"}\n{\"say\":\"तीसरा।\"}");
        await All(_tutor.AskAsync(Q("पत्ता हरा क्यों है?") with { GoesOn = true, HeardLast = ["पहला।", "दूसरा।"] }, Now));
        var text = _claude.Talks[0].Turns[1].Text;
        Assert.Contains("Go on", text);
        Assert.Contains("\"पत्ता हरा क्यों है?\"", text);
        Assert.Contains("पहला। दूसरा।", text);
        Assert.DoesNotContain("तीसरा", text);
        Assert.Contains("language of that question", text);
    }

    [Fact]
    public async Task Going_on_works_when_nothing_was_heard()
    {
        await Ask("Why?", "{\"say\":\"One.\"}");
        await All(_tutor.AskAsync(Q("Why?") with { GoesOn = true }, Now));
        Assert.Contains("nothing of it", _claude.Talks[0].Turns[1].Text);
    }

    [Fact]
    public async Task The_AI_is_told_what_was_heard_of_an_answer_that_was_interrupted()
    {
        await Ask("Why?", "{\"say\":\"One.\"}\n{\"say\":\"Two.\"}");
        await Ask("What do you mean?", heard: ["One."]);
        var text = _claude.Talks[0].Turns[1].Text;
        Assert.Contains("interrupted", text);
        Assert.Contains("\"Why?\"", text);
        Assert.Contains("\"One.\"", text);
        Assert.DoesNotContain("Two.", text);
        Assert.EndsWith("What do you mean?", text);

        // In a summary too, only what was heard.
        _settings.Save(_settings.Current with { Level = Level.PhD });
        await Ask("And?");
        Assert.DoesNotContain("Two.", _claude.Talks[1].Turns[0].Text);
        Assert.Contains("One.", _claude.Talks[1].Turns[0].Text);
    }

    [Fact]
    public async Task An_answer_heard_to_its_end_needs_no_note()
    {
        await Ask("Why?", "{\"say\":\"One.\"}\n{\"say\":\"Two.\"}");
        await Ask("And?", heard: ["One.", "Two."]);
        Assert.Equal("And?", _claude.Talks[0].Turns[1].Text);
    }

    /// <summary>A process can end between the look at it and the question. Then only that one question is lost on it.</summary>
    [Fact]
    public async Task One_that_started_anew_unseen_gets_the_summary_with_the_next_question()
    {
        await Ask("What is it?", "{\"say\":\"A leaf.\"}");
        _claude.Talks[0].StartsAnewUnseen = true;
        await Ask("Why?", "{\"say\":\"Because.\"}", heard: ["A leaf."]);
        Assert.Equal("Why?", _claude.Talks[0].Turns[1].Text);
        await Ask("And?", heard: ["Because."]);
        Assert.Contains("A leaf.", Assert.Single(_claude.Talks).Turns[2].Text);
        await Ask("Then?", heard: ["Hello."]);
        Assert.Equal("Then?", _claude.Talks[0].Turns[3].Text);
    }

    [Fact]
    public async Task A_summary_whose_question_failed_is_given_again()
    {
        await Ask("What is it?", "{\"say\":\"A leaf.\"}");
        _settings.Save(_settings.Current with { Level = Level.PhD });
        _claude.Replies.Enqueue(new() { Failure = new(AiFailure.Offline, "No network.") });
        await Assert.ThrowsAsync<AiException>(() => All(_tutor.AskAsync(Q("Why?") with { HeardLast = ["A leaf."] }, Now)));
        await Ask("Why?");
        Assert.Contains("A leaf.", _claude.Talks[1].Turns[1].Text);
        Assert.DoesNotContain("interrupted", _claude.Talks[1].Turns[1].Text);
    }

    [Fact]
    public async Task Preparing_starts_the_conversation_once()
    {
        await _tutor.PrepareAsync(false, Now);
        await _tutor.PrepareAsync(false, Now);
        Assert.Empty(Assert.Single(_claude.Talks).Turns);
        await Ask("Hi?");
        Assert.Single(_claude.Talks);

        // How large the picture is was not known when it started.
        Assert.Contains("1000x500", _claude.Talks[0].Turns[0].Text);
    }

    [Fact]
    public async Task Preparing_during_an_answer_does_not_disturb_it()
    {
        var more = new TaskCompletionSource();
        _claude.Replies.Enqueue(new("{\"say\":\"One.\"}\n") { Wait = more.Task, After = ["{\"say\":\"Two.\"}\n"] });
        await using var answer = _tutor.AskAsync(Q("Hi?"), Now).GetAsyncEnumerator(Now);
        await answer.MoveNextAsync();
        _settings.Save(_settings.Current with { Level = Level.PhD });
        var preparing = _tutor.PrepareAsync(false, Now);
        await Task.Delay(100, Now);
        Assert.False(preparing.IsCompleted);
        Assert.False(_claude.Talks[0].IsClosed);
        more.SetResult();
        Assert.True(await answer.MoveNextAsync());
        Assert.Equal(new Say("Two."), answer.Current);
        Assert.False(await answer.MoveNextAsync());
        await preparing.WaitAsync(TimeSpan.FromSeconds(5), Now);
        Assert.True(_claude.Talks[0].IsClosed);
        Assert.Equal(2, _claude.Talks.Count);
    }

    [Fact]
    public async Task A_failure_reaches_the_caller_after_the_commands_that_arrived()
    {
        _claude.Replies.Enqueue(new("{\"say\":\"One.\"}\n{\"say\":\"Tw") { Failure = new(AiFailure.UsageLimit, "Until 5 pm.") });
        var heard = new List<ScriptCommand>();
        var e = await Assert.ThrowsAsync<AiException>(async () =>
        {
            await foreach (var command in _tutor.AskAsync(Q("Hi?"), Now))
            {
                heard.Add(command);
            }
        });
        Assert.Equal((AiFailure.UsageLimit, "Until 5 pm."), (e.Failure, e.Message));
        Assert.Equal([new Say("One.")], heard);
    }

    [Fact]
    public async Task Cancelling_leaves_the_tutor_usable()
    {
        using var stop = new CancellationTokenSource();
        _claude.Replies.Enqueue(new("{\"say\":\"One.\"}\n") { Wait = Task.Delay(Timeout.Infinite, Now) });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in _tutor.AskAsync(Q("Why?"), stop.Token))
            {
                stop.Cancel();
            }
        });
        await Ask("What?", heard: ["One."]);
        Assert.Contains("interrupted", Assert.Single(_claude.Talks).Turns[1].Text);
    }

    [Fact]
    public async Task Unreadable_lines_are_logged_and_skipped()
    {
        Assert.Equal([new Say("One.")], await Ask("Hi?", "Sure! Here it is\n{\"circle\":[1]}\n{\"say\":\"One.\"}"));
        Assert.Equal(2, _log.Count);
        Assert.Contains("circle", _log[1]);

        // The app's log keeps only what comes before the first colon, so nothing of the answer may stand there.
        Assert.All(_log, line => Assert.StartsWith("A line of an answer was skipped: ", line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Closing_ends_an_answer_and_its_conversation()
    {
        _claude.Replies.Enqueue(new("{\"say\":\"One.\"}\n") { Wait = Task.Delay(Timeout.Infinite, Now) });
        await using var answer = _tutor.AskAsync(Q("Why?"), Now).GetAsyncEnumerator(Now);
        await answer.MoveNextAsync();
        var next = answer.MoveNextAsync().AsTask();
        var closing = _tutor.DisposeAsync().AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next.WaitAsync(TimeSpan.FromSeconds(5), Now));
        await answer.DisposeAsync();
        await closing.WaitAsync(TimeSpan.FromSeconds(5), Now);
        Assert.True(_claude.Talks[0].IsClosed);
        await _tutor.DisposeAsync();
    }

    [Fact]
    public async Task The_offers_and_checks_are_those_of_the_connections()
    {
        Assert.Equal([ConnectionIds.ClaudeCode, ConnectionIds.Codex, ConnectionIds.Api], _tutor.Offers.Select(o => o.ConnectionId));
        Assert.All(_tutor.Offers.Where(o => o.ConnectionId != ConnectionIds.Api), o => Assert.Contains(o.Models, m => m.Id == o.Normal));
        Assert.Equal(new(true, null, "codex 1"), await _tutor.CheckAsync(ConnectionIds.Codex, Now));
        Assert.Equal(AiFailure.NotInstalled, (await _tutor.CheckAsync("other", Now)).Problem);
    }

    [Theory]
    [InlineData(4, 0, true)]
    [InlineData(3, 1, true)]
    [InlineData(2, 2, false)]
    public async Task A_test_draws_well_with_three_right_circles(int right, int wrong, bool drawsWell)
    {
        var lines = TestPicture.Parts.Take(right).Select(p => p.Place)
            .Concat(TestPicture.Parts.Skip(right).Take(wrong).Select(p => new RectD(p.Place.X + p.Place.Width, p.Place.Y, p.Place.Width, p.Place.Height)))
            .Select(r => ScriptWriter.Line(new Circle(new(r.X + (r.Width / 2), r.Y + (r.Height / 2)), r.Width / 2, r.Height / 2, null, null)));
        _codex.Replies.Enqueue(new("{\"say\":\"Look.\"}\n" + string.Join('\n', lines)));
        var result = await _tutor.TestAsync(new(ConnectionIds.Codex, "m"), Now);
        Assert.Equal((true, drawsWell, null), (result.Works, result.DrawsWell, result.Problem));
        var talk = Assert.Single(_codex.Talks);
        Assert.True(talk.IsClosed);
        Assert.Equal("m", talk.Options.Model);
        Assert.InRange(Assert.Single(talk.Turns).Image!.Png.Length, 1000, 1_000_000);
        Assert.InRange(talk.Turns[0].Image!.Width, 1, 1568);
    }

    [Fact]
    public async Task A_test_says_why_it_does_not_work()
    {
        _codex.Replies.Enqueue(new() { Failure = new(AiFailure.SignedOut, "Please sign in.") });
        var result = await _tutor.TestAsync(new(ConnectionIds.Codex, "m"), Now);
        Assert.Equal((false, false, "Please sign in."), (result.Works, result.DrawsWell, result.Problem));
        _codex.Replies.Enqueue(new("I cannot draw."));
        Assert.False((await _tutor.TestAsync(new(ConnectionIds.Codex, "m"), Now)).Works);
    }

    /// <summary>The page about privacy says what goes out with a test. The student's own words are not in it.</summary>
    [Fact]
    public async Task A_test_sends_no_wish_of_the_student()
    {
        _settings.Save(_settings.Current with { Preferences = ["examples from my village"], Level = Level.Grade4 });
        await _tutor.TestAsync(new(ConnectionIds.Codex, "m"), Now);
        var talk = Assert.Single(_codex.Talks);
        Assert.Contains("grade 4", talk.Options.Instructions);
        Assert.DoesNotContain("village", talk.Options.Instructions + Assert.Single(talk.Turns).Text);
        Assert.DoesNotContain("always wants", talk.Options.Instructions);
    }

    /// <summary>The settings page may test an AI while the student goes on asking.</summary>
    [Fact]
    public async Task A_test_leaves_the_conversation_alone()
    {
        await Ask("One?");
        await _tutor.TestAsync(new(ConnectionIds.ClaudeCode, "claude-sonnet-5-6"), Now);
        await Ask("Two?");
        Assert.Equal(["One?", "Two?"], _claude.Talks[0].Turns.Select(t => t.Text));
    }

    /// <summary>The student switches to an AI that is not there, asks, and switches back. Nothing was heard of that question.</summary>
    [Fact]
    public async Task A_question_whose_AI_cannot_start_does_not_spoil_what_is_remembered()
    {
        await Ask("What is it?", "{\"say\":\"A leaf.\"}");
        await FailToStart(heard: ["A leaf."]);
        await Ask("And?", heard: []);
        var text = _claude.Talks[^1].Turns[0].Text;
        Assert.DoesNotContain("interrupted", text);
        Assert.Contains("You: A leaf.", text);
    }

    [Fact]
    public async Task The_note_about_an_interruption_waits_for_a_question_that_is_answered()
    {
        await Ask("What is it?", "{\"say\":\"A leaf.\"}\n{\"say\":\"It is green.\"}");
        await FailToStart(heard: ["A leaf."]);
        await Ask("And?", heard: []);
        Assert.Contains("interrupted your answer to \"What is it?\". They heard only: \"A leaf.\"", _claude.Talks[^1].Turns[0].Text);
        await Ask("Then?");
        Assert.Equal("Then?", _claude.Talks[^1].Turns[1].Text);
    }

    /// <summary>Not every conversation keeps a question whose answer was cut off.</summary>
    [Fact]
    public async Task Two_interruptions_in_a_row_are_both_told()
    {
        foreach (var (question, heard) in new[] { ("What is it?", "Hello."), ("Why is it green?", "A leaf.") })
        {
            _claude.Replies.Enqueue(new("{\"say\":\"A leaf.\"}\n") { Failure = new(AiFailure.Unknown, "Cut off.") });
            await Assert.ThrowsAsync<AiException>(() => Ask(question, heard: [heard]));
        }

        await Ask("And?", heard: ["A leaf."]);
        var text = Assert.Single(_claude.Talks).Turns[2].Text;
        Assert.Contains("What is it?", text);
        Assert.Contains("Why is it green?", text);
    }

    /// <summary>What cut the answer off usually also breaks the first try to go on.</summary>
    [Fact]
    public async Task With_the_real_teacher_going_on_after_a_failed_try_does_not_start_again()
    {
        _claude.Replies.Enqueue(new("{\"say\":\"One.\"}\n{\"say\":\"Two.\"}\n") { Failure = new(AiFailure.Offline, "No network.") });
        _claude.Replies.Enqueue(new() { Failure = new(AiFailure.Offline, "No network.") });
        _claude.Replies.Enqueue(new("{\"say\":\"Three.\"}\n") { Failure = new(AiFailure.Offline, "No network.") });
        await using var teacher = RealTeacher();
        await Until(teacher, () => teacher.Ask("Why?"), TeacherState.Problem);
        await Until(teacher, teacher.Continue, TeacherState.Problem);
        await Until(teacher, teacher.Retry, TeacherState.Problem);
        await Until(teacher, teacher.Continue, TeacherState.Idle);
        var turns = _claude.Talks.SelectMany(t => t.Turns).Select(t => t.Text).ToList();
        Assert.Equal(4, turns.Count);
        Assert.Contains("The student heard this much: \"One. Two.\"", turns[1]);
        Assert.Contains("The student heard this much: \"One. Two.\"", turns[2]);
        Assert.Contains("The student heard this much: \"One. Two. Three.\"", turns[3]);
    }

    /// <summary>What was heard "last" is then still from the answer before the attempt.</summary>
    [Fact]
    public async Task Sentences_heard_before_are_not_taken_for_those_of_an_attempt_that_was_not_heard()
    {
        await Ask("Why?", "{\"say\":\"One.\"}\n{\"say\":\"Two.\"}\n{\"say\":\"Three.\"}");
        _claude.Replies.Enqueue(new("{\"say\":\"Three again.\"}"));
        await All(_tutor.AskAsync(Q("Why?") with { GoesOn = true, HeardLast = ["One.", "Two."] }, Now));

        await All(_tutor.AskAsync(Q("Why?") with { GoesOn = true, HeardLast = ["One.", "Two."] }, Now));
        Assert.Contains("The student heard this much: \"One. Two.\"", _claude.Talks[0].Turns[2].Text);
    }

    [Fact]
    public async Task An_ordinary_question_after_such_an_attempt_tells_what_was_heard_of_the_whole_answer()
    {
        await Ask("Why?", "{\"say\":\"One.\"}\n{\"say\":\"Two.\"}");
        _claude.Replies.Enqueue(new("{\"say\":\"Two again.\"}"));
        await All(_tutor.AskAsync(Q("Why?") with { GoesOn = true, HeardLast = ["One."] }, Now));
        _settings.Save(_settings.Current with { Level = Level.PhD });

        await Ask("And?", heard: ["One."]);
        var text = _claude.Talks[1].Turns[0].Text;
        Assert.Contains("They heard only: \"One.\"", text);
        Assert.Equal(1, text.Split("You: One.").Length - 1);
        Assert.DoesNotContain("Two again.", text);
    }

    [Fact]
    public async Task With_the_real_teacher_an_AI_that_cannot_start_leaves_no_false_note()
    {
        await using var teacher = RealTeacher();
        await Until(teacher, () => teacher.Ask("What is it?"), TeacherState.Idle);
        _settings.Save(_settings.Current with { Quick = new(ConnectionIds.Codex, "m") });
        _codex.CannotStart = new(AiFailure.NotInstalled, "Codex was not found.");
        await Until(teacher, () => teacher.Ask("Why?"), TeacherState.Problem);
        _settings.Save(_settings.Current with { Quick = new(ConnectionIds.ClaudeCode, "m") });
        await Until(teacher, () => teacher.Ask("And?"), TeacherState.Idle);
        Assert.DoesNotContain("interrupted", _claude.Talks[^1].Turns[^1].Text);
        Assert.Contains("You: Hello.", _claude.Talks[^1].Turns[^1].Text);
    }

    [Fact]
    public async Task With_the_real_teacher_a_locked_screen_leaves_no_false_note()
    {
        await using var teacher = RealTeacher();
        await Until(teacher, () => teacher.Ask("What is it?"), TeacherState.Idle);
        _screen.IsUnavailable = true;
        await Until(teacher, () => teacher.Ask("Why?"), TeacherState.Problem);
        _screen.IsUnavailable = false;
        await Until(teacher, () => teacher.Ask("And?"), TeacherState.Idle);
        Assert.Equal(["What is it?", "And?"], _claude.Talks[0].Turns.Select(t => t.Text));
    }

    /// <summary>The rest arrives, but the student stops it while its first drawing is still being made.</summary>
    [Fact]
    public async Task With_the_real_teacher_a_rest_that_was_stopped_unheard_is_asked_for_again_from_the_same_place()
    {
        _claude.Replies.Enqueue(new("{\"say\":\"One.\"}\n{\"say\":\"Two.\"}\n") { Failure = new(AiFailure.Offline, "No network.") });
        _claude.Replies.Enqueue(new("{\"circle\":[500,250,50,50]}\n{\"say\":\"Three.\"}\n"));
        await using var teacher = RealTeacher();
        await Until(teacher, () => teacher.Ask("Why?"), TeacherState.Problem);
        _stage.Length = TimeSpan.FromSeconds(20);
        await Until(teacher, teacher.Continue, TeacherState.Answering);
        await Task.Delay(100, Now);
        teacher.Stop();
        await Until(teacher, teacher.Continue, TeacherState.Idle);
        var turns = _claude.Talks[0].Turns;
        Assert.Equal(3, turns.Count);
        Assert.Contains("The student heard this much: \"One. Two.\"", turns[2].Text);
    }

    [Fact]
    public async Task A_board_question_goes_to_Deep()
    {
        _settings.Save(_settings.Current with { Quick = new(ConnectionIds.ClaudeCode, "A"), Deep = new(ConnectionIds.ClaudeCode, "B") });
        await Ask("Explain it in depth.", board: Board());
        var talk = Assert.Single(_claude.Talks);
        Assert.Equal(("B", Instructions.ForBoard(_settings.Current, 1000, 500)), (talk.Options.Model, talk.Options.Instructions));
    }

    [Fact]
    public async Task Deep_may_be_another_connection_and_must_be_allowed_at_this_age()
    {
        _settings.Save(_settings.Current with { Deep = new(ConnectionIds.Codex, "B") });
        await Ask("Why?", board: Board());
        Assert.Empty(_claude.Talks);
        Assert.Single(_codex.Talks);

        _settings.Save(new() { Age = AgeBand.From13To17, Quick = new(ConnectionIds.Codex, "m"), Deep = new(ConnectionIds.ClaudeCode, "B") });
        await Assert.ThrowsAsync<AiException>(() => Ask("Why?", board: Board()));
        Assert.Empty(_claude.Talks);
        Assert.True(_codex.Talks[0].IsClosed);
    }

    /// <summary>Without another choice it is the same AI, but told other things.</summary>
    [Fact]
    public async Task Both_conversations_stay_open()
    {
        var board = Board();
        await Ask("One?");
        await Ask("Two?", board: board);
        await Ask("Three?");
        await Ask("Four?", board: board);
        Assert.Equal([2, 2], _claude.Talks.Select(t => t.Turns.Count));
        Assert.All(_claude.Talks, t => Assert.Equal("claude-sonnet-5-6", t.Options.Model));
        Assert.All(_claude.Talks, t => Assert.False(t.IsClosed));
    }

    [Fact]
    public async Task Preparing_for_the_board_starts_Deep_only()
    {
        await _tutor.PrepareAsync(true, Now);
        await _tutor.PrepareAsync(true, Now);
        Assert.Contains("blackboard", Assert.Single(_claude.Talks).Options.Instructions);
        await Ask("Why?", board: Board());
        Assert.Single(_claude.Talks);
    }

    [Fact]
    public async Task Deep_is_told_what_was_said_on_the_screen()
    {
        await Ask("What is a leaf?", "{\"say\":\"A small kitchen.\"}");
        await Ask("Explain it in depth.", heard: ["A small kitchen."], board: Board());
        var text = Assert.Single(_claude.Talks[1].Turns).Text;
        Assert.Contains("Student: What is a leaf?\nYou: A small kitchen.", text);
        Assert.EndsWith("Explain it in depth.", text);
    }

    [Fact]
    public async Task Each_is_told_only_what_it_missed_at_the_other()
    {
        var board = Board();
        await Ask("What is a leaf?", "{\"say\":\"A small kitchen.\"}");
        await Ask("And its veins?", "{\"say\":\"They are pipes.\"}", ["A small kitchen."], board);
        await Ask("And the stem?", "{\"say\":\"It holds all up.\"}", ["They are pipes."]);
        var onScreen = _claude.Talks[0].Turns[1].Text;
        Assert.Contains("Student: And its veins?\nYou: They are pipes.", onScreen);
        Assert.DoesNotContain("A small kitchen.", onScreen);
        await Ask("And a flower?", heard: ["It holds all up."]);
        Assert.Equal("And a flower?", _claude.Talks[0].Turns[2].Text);

        await Ask("And the root?", heard: ["Hello."], board: board);
        var onBoard = _claude.Talks[1].Turns[1].Text;
        Assert.Contains("It holds all up.", onBoard);
        Assert.Contains("And a flower?", onBoard);
        Assert.DoesNotContain("pipes", onBoard);
    }

    /// <summary>Only the one asked next gets the note, and the other one would go on thinking that all of it was heard.</summary>
    [Fact]
    public async Task An_answer_cut_short_at_one_is_told_to_both()
    {
        var board = Board();
        await Ask("Why?", "{\"say\":\"One.\"}\n{\"say\":\"Two.\"}", board: board);
        await Ask("What is this?", heard: ["One."]);
        Assert.Contains("They heard only: \"One.\"", _claude.Talks[1].Turns[0].Text);
        await Ask("And?", board: board);
        Assert.Contains("Student: Why?\nYou: One.\n", _claude.Talks[0].Turns[1].Text);
    }

    [Fact]
    public async Task Deep_knows_the_blocks_by_name()
    {
        var board = Board(
            ("b1", Writer.Teacher, new BoardText(BoardTextKind.Heading, "Limits")),
            ("b3", Writer.Teacher, new BoardText(BoardTextKind.Note, "x is in [0.25,0.75]")),
            ("b4", Writer.Student, new BoardText(BoardTextKind.Note, "Why?")));
        await Ask("Make the notes shorter.", board: board);
        var text = _claude.Talks[0].Turns[0].Text;
        Assert.Contains("b1 {\"heading\":\"Limits\"}\nb3 {\"note\":\"x is in [0.25,0.75]\"}\nb4 {\"note\":\"Why?\"} (by the student)", text);
        Assert.EndsWith("The student now asks: Make the notes shorter.", text);
    }

    /// <summary>A board grows without end, and all of this is read again with every question.</summary>
    [Fact]
    public async Task Of_a_long_board_the_newest_sixty_blocks_are_told_and_all_that_was_said()
    {
        var board = Board([.. Enumerable.Range(1, 70).Select(i => ($"b{i}", Writer.Teacher, (ScriptCommand)new BoardText(BoardTextKind.Note, $"note {i}.")))]);
        await Ask("Why?", board: board with { Talk = [.. Enumerable.Range(1, 50).Select(i => new TalkLine(false, $"Sentence {i}."))] });
        var text = _claude.Talks[0].Turns[0].Text;
        Assert.DoesNotContain("note 10.", text);
        Assert.Contains("note 11.", text);
        Assert.Contains("note 70.", text);

        // Or it would think that nothing came before them.
        Assert.Contains("On the board now, without the 10 oldest blocks, which are still there:\nb11 ", text);
        Assert.Contains("You: Sentence 1.\n", text);
        Assert.Contains("Sentence 50.", text);
    }

    [Fact]
    public async Task An_empty_board_is_called_empty_and_drawings_on_the_screen_are_left_out()
    {
        await All(_tutor.AskAsync(Q("Why?") with { Board = Board(), AlreadyDrawn = [new Circle(new(1, 2), 3, 4, null, null)] }, Now));
        var text = _claude.Talks[0].Turns[0].Text;
        Assert.Contains("The board is empty.", text);
        Assert.DoesNotContain("circle", text);
    }

    [Fact]
    public async Task Deep_is_told_what_was_said_on_a_reopened_board_once()
    {
        var board = Board() with { Talk = [new(true, "What is a root?"), new(false, "It drinks."), new(false, "It holds on.")] };
        await Ask("What is a leaf?", "{\"say\":\"A small kitchen.\"}");
        await Ask("And?", heard: ["A small kitchen."], board: board);
        var text = _claude.Talks[1].Turns[0].Text;
        Assert.Contains("Student: What is a root?\nYou: It drinks.\nYou: It holds on.", text);
        Assert.Contains("A small kitchen.", text);
        await Ask("More?", board: board);
        Assert.DoesNotContain("It drinks.", _claude.Talks[1].Turns[1].Text);

        // The same conversation goes on with a board from last week.
        await Ask("Here?", board: Board() with { Talk = [new(true, "What is rain?")] });
        Assert.Contains("What is rain?", _claude.Talks[1].Turns[2].Text);
    }

    /// <summary>The first question brings the old talk, but the conversation may not have kept it.</summary>
    [Fact]
    public async Task What_was_said_on_a_reopened_board_is_told_again_after_a_cut_off()
    {
        var board = Board() with { Talk = [new(true, "What is a root?"), new(false, "It drinks.")] };
        await Ask("What is a leaf?", "{\"say\":\"A small kitchen.\"}");
        _claude.Replies.Enqueue(new("{\"say\":\"It has hairs.\"}\n") { Failure = new(AiFailure.Unknown, "Cut off.") });
        await Assert.ThrowsAsync<AiException>(() => Ask("How does it drink?", heard: ["A small kitchen."], board: board));

        var now = board with { Talk = [.. board.Talk, new(true, "How does it drink?"), new(false, "It has hairs.")] };
        await Ask("And then?", heard: ["It has hairs."], board: now);
        var text = _claude.Talks[1].Turns[1].Text;
        Assert.Contains("You: It drinks.\nStudent: How does it drink?\nYou: It has hairs.", text);
        Assert.Equal(2, text.Split("Student: How does it drink?").Length);
        Assert.Contains("A small kitchen.", text);
        await Ask("More?", board: now);
        Assert.Equal("The board is empty.\n\nThe student now asks: More?", _claude.Talks[1].Turns[2].Text);
    }

    public static TheoryData<string> Restarts => new("preference", "pictures", "does not remember", "unseen");

    [Theory]
    [MemberData(nameof(Restarts))]
    public async Task What_was_said_on_a_reopened_board_is_told_again_after_a_restart(string why)
    {
        var board = Board() with { Talk = [new(true, "What is a root?"), new(false, "It drinks.")] };
        for (var i = 0; i < (why == "pictures" ? 12 : 1); i++)
        {
            await Ask("How?", "{\"say\":\"By hairs.\"}", i == 0 ? [] : ["By hairs."], board);
        }

        var now = board with { Talk = [.. board.Talk, new(true, "How?"), new(false, "By hairs.")] };
        switch (why)
        {
            case "preference":
                _settings.Save(_settings.Current with { Preferences = ["short notes"] });
                break;
            case "does not remember":
                _claude.Talks[0].Remembers = false;
                break;
            case "unseen":
                // It is seen only after this question, so the next one brings all of it.
                _claude.Talks[0].StartsAnewUnseen = true;
                await Ask("Hm?", heard: ["By hairs."], board: now);
                break;
        }

        await Ask("And then?", heard: why == "unseen" ? ["Hello."] : ["By hairs."], board: now);
        var text = _claude.Talks[^1].Turns[^1].Text;
        Assert.Contains("Student: What is a root?\nYou: It drinks.\nStudent: How?\nYou: By hairs.", text);
        Assert.Equal(2, text.Split("By hairs.").Length);
    }

    [Fact]
    public async Task Deep_is_told_when_it_is_another_board()
    {
        const string Another = "This is another board";
        var (first, second) = (Board(("b1", Writer.Teacher, new BoardText(BoardTextKind.Note, "old"))), Board(("b1", Writer.Teacher, new BoardText(BoardTextKind.Note, "new"))));
        await Ask("One?", board: first);
        await Ask("Two?", board: first);
        _claude.Replies.Enqueue(new("{\"say\":\"Hm.\"}\n") { Failure = new(AiFailure.Unknown, "Cut off.") });
        await Assert.ThrowsAsync<AiException>(() => Ask("Three?", board: first));
        await Ask("Four?", board: second);
        await Ask("Five?", board: second);
        await Ask("Six?", board: first);
        Assert.Equal([false, false, false, true, false, true], Assert.Single(_claude.Talks).Turns.Select(t => t.Text.Contains(Another, StringComparison.Ordinal)));
        Assert.Contains("only the blocks listed here exist.\n\nOn the board now:\nb1 {\"note\":\"new\"}", _claude.Talks[0].Turns[3].Text);
    }

    [Fact]
    public async Task Of_another_long_board_it_is_not_said_that_only_the_newest_blocks_exist()
    {
        var board = Board([.. Enumerable.Range(1, 61).Select(i => ($"b{i}", Writer.Teacher, (ScriptCommand)new BoardText(BoardTextKind.Note, $"note {i}.")))]);
        await Ask("One?", board: Board());
        await Ask("Two?", board: board);
        var text = _claude.Talks[0].Turns[1].Text;
        Assert.Contains("This is another board than before, and no block of that one is on it.", text);
        Assert.Contains("without the oldest block, which is still there:\nb2 ", text);
        Assert.DoesNotContain("only the blocks listed here exist", text);
    }

    [Fact]
    public async Task The_talk_on_a_board_is_not_told_twice_when_it_is_remembered()
    {
        var board = Board();
        await Ask("What is a root?", "{\"say\":\"It drinks.\"}", board: board);
        _settings.Save(_settings.Current with { Level = Level.PhD });
        await Ask("And?", heard: ["It drinks."], board: board with { Talk = [new(true, "What is a root?"), new(false, "It drinks.")] });
        Assert.Equal(2, _claude.Talks[1].Turns[0].Text.Split("It drinks.").Length);
    }

    /// <summary>Quick only hands the question over. Deep must not read that it was answered with nothing.</summary>
    [Fact]
    public async Task Sending_a_question_to_the_board_is_no_answer()
    {
        await Ask("Why?", "{\"say\":\"One.\"}\n{\"say\":\"Two.\"}");
        Assert.Equal([new OpenBoard()], await Ask("Explain it in depth.", "{\"board\":\"open\"}", ["One."]));
        await Ask("Explain it in depth.", "{\"say\":\"Three.\"}", ["One."], Board());
        var text = _claude.Talks[1].Turns[0].Text;
        Assert.DoesNotContain("Student: Explain it in depth.", text);
        Assert.Contains("They heard only: \"One.\"", text);

        await Ask("And?", heard: ["Three."]);
        Assert.Contains("Student: Explain it in depth.\nYou: Three.", _claude.Talks[0].Turns[2].Text);
    }

    [Fact]
    public async Task Twelve_pictures_are_counted_for_each()
    {
        var board = Board();
        await Ask("On the screen?");
        for (var i = 0; i < 13; i++)
        {
            await Ask("On the board?", board: board);
        }

        await Ask("On the screen?");
        Assert.Equal([2, 12, 1], _claude.Talks.Select(t => t.Turns.Count));
        Assert.Equal([false, true, false], _claude.Talks.Select(t => t.IsClosed));
    }

    [Fact]
    public async Task Forgetting_and_closing_end_both()
    {
        await Ask("What is a volcano?");
        await Ask("In depth?", board: Board());
        await _tutor.ForgetAsync(Now);
        Assert.All(_claude.Talks, t => Assert.True(t.IsClosed));
        await Ask("What is a river?");
        await Ask("And a lake?", board: Board());
        Assert.All(_claude.Talks.Skip(2), t => Assert.DoesNotContain("volcano", t.Turns[0].Text));
        await _tutor.DisposeAsync();
        Assert.All(_claude.Talks, t => Assert.True(t.IsClosed));
    }

    [Fact]
    public async Task A_new_preference_reaches_both_with_the_next_question()
    {
        await Ask("One?");
        await Ask("Two?", board: Board());
        _settings.Save(_settings.Current with { Preferences = ["short notes"] });
        await Ask("One?");
        await Ask("Two?", board: Board());
        _settings.Save(_settings.Current with { Preferences = ["short notes"] });
        await Ask("One?");
        Assert.Equal([false, false, true, true], _claude.Talks.Select(t => t.Options.Instructions.Contains("short notes", StringComparison.Ordinal)));
    }

    /// <summary>The wish comes in an answer, and a new conversation at once would break that off.</summary>
    [Fact]
    public async Task A_preference_in_the_middle_of_an_answer_waits_for_the_next_question()
    {
        var (board, more) = (Board(), new TaskCompletionSource());
        _claude.Replies.Enqueue(new("{\"prefer\":\"cricket\"}\n") { Wait = more.Task, After = ["{\"say\":\"Two.\"}\n"] });
        await using (var answer = _tutor.AskAsync(Q("Always cricket") with { Board = board }, Now).GetAsyncEnumerator(Now))
        {
            await answer.MoveNextAsync();
            _settings.Save(_settings.Current with { Preferences = [((Prefer)answer.Current).Text] });
            var preparing = _tutor.PrepareAsync(true, Now);
            await Task.Delay(100, Now);
            Assert.False(preparing.IsCompleted || _claude.Talks[0].IsClosed);
            more.SetResult();
            Assert.True(await answer.MoveNextAsync());
            Assert.Equal(new Say("Two."), answer.Current);
            Assert.False(await answer.MoveNextAsync());
        }

        await Ask("And now?", board: board with { Talk = [new(true, "Always cricket"), new(false, "Two.")] });
        Assert.Equal(2, _claude.Talks.Count);
        Assert.Contains("- cricket", _claude.Talks[1].Options.Instructions, StringComparison.Ordinal);
        Assert.Contains("Student: Always cricket", _claude.Talks[1].Turns[0].Text, StringComparison.Ordinal);
    }

    private async Task FailToStart(string[] heard)
    {
        var before = _settings.Current;
        _settings.Save(before with { Quick = new(ConnectionIds.Codex, "m") });
        _codex.CannotStart = new(AiFailure.NotInstalled, "Codex was not found.");
        await Assert.ThrowsAsync<AiException>(() => Ask("Lost?", heard: heard));
        _settings.Save(before);
    }

    private Teacher RealTeacher()
    {
        var time = TimeProvider.System;
        return new(new(
            new FakeTalkKey(), new FakeMicrophone(time), new FakeRecognizer(time), _screen, new FakeElementFinder(),
            new FakeSpeaker(time) { Length = TimeSpan.FromMilliseconds(5) }, _stage, new FakeBoardStage(time), _tutor, _settings, time));
    }

    private static async Task Until(Teacher teacher, Action start, TeacherState end)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Look(TeacherView view)
        {
            if (view.State == end)
            {
                done.TrySetResult();
            }
        }

        // It is idle or showing a problem already; only what comes after thinking began counts.
        void Begun(TeacherView view)
        {
            if (view.State == TeacherState.Thinking)
            {
                teacher.Changed -= Begun;
                teacher.Changed += Look;
            }
        }

        teacher.Changed += Begun;
        start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(5), Now);
        teacher.Changed -= Look;
    }

    private static TutorQuestion Q(string text) => new(text, false, FakeScreenReader.PictureOf(FakeScreenReader.DefaultMonitor), [], []);

    private static BoardSight Board(params (string Id, Writer By, ScriptCommand Content)[] blocks) => new(Guid.NewGuid(), "", blocks, []);

    private Task<List<ScriptCommand>> Ask(string text, string? answer = null, string[]? heard = null, BoardSight? board = null)
    {
        if (answer is not null)
        {
            Array.ForEach([_claude, _codex, _api], c => { c.Replies.Clear(); c.Replies.Enqueue(new(answer)); });
        }

        return All(_tutor.AskAsync(Q(text) with { HeardLast = heard ?? ["Hello."], Board = board }, Now));
    }

    private static async Task<List<ScriptCommand>> All(IAsyncEnumerable<ScriptCommand> commands)
    {
        var all = new List<ScriptCommand>();
        await foreach (var command in commands)
        {
            all.Add(command);
        }

        return all;
    }

    private sealed class Reply(params string[] pieces)
    {
        public string[] Pieces => pieces;

        public Task? Wait { get; init; }

        public string[] After { get; init; } = [];

        public AiException? Failure { get; init; }
    }

    private sealed class FakeConnection(string id) : IAiConnection
    {
        public string Id => id;

        public Queue<Reply> Replies { get; } = new();

        public List<FakeTalk> Talks { get; } = [];

        public Task<AiStatus> CheckAsync(CancellationToken ct) => Task.FromResult(new AiStatus(true, null, $"{id} 1"));

        public AiException? CannotStart { get; set; }

        /// <summary>It is ready when this is over.</summary>
        public Task Starting { get; set; } = Task.CompletedTask;

        public async Task<IAiConversation> StartAsync(AiOptions options, CancellationToken ct)
        {
            await Starting.WaitAsync(ct);
            if (CannotStart is { } problem)
            {
                throw problem;
            }

            var talk = new FakeTalk(this, options);
            Talks.Add(talk);
            return talk;
        }
    }

    private sealed class FakeTalk(FakeConnection connection, AiOptions options) : IAiConversation, ICountsStarts
    {
        public AiOptions Options => options;

        public List<AiTurn> Turns { get; } = [];

        public bool IsClosed { get; private set; }

        public bool Remembers { get; set; } = true;

        public bool StartsAnewUnseen { get; set; }

        public int Starts { get; private set; } = 1;

        public async IAsyncEnumerable<string> SendAsync(AiTurn turn, [EnumeratorCancellation] CancellationToken ct)
        {
            Turns.Add(turn);
            Starts += StartsAnewUnseen ? 1 : 0;
            StartsAnewUnseen = false;
            var reply = connection.Replies.TryDequeue(out var next) ? next : new("{\"say\":\"Hello.\"}");
            foreach (var piece in reply.Pieces)
            {
                yield return piece;
            }

            await (reply.Wait ?? Task.CompletedTask).WaitAsync(ct);
            if (reply.Failure is { } failure)
            {
                throw failure;
            }

            foreach (var piece in reply.After)
            {
                yield return piece;
            }
        }

        public ValueTask DisposeAsync()
        {
            IsClosed = true;
            return default;
        }
    }
}
