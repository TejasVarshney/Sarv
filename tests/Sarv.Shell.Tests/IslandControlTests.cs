using Sarv.Core.Teaching;
using Sarv.Fakes;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

/// <summary>When the island opens and closes, and who has the keyboard.</summary>
public class IslandControlTests
{
    private static readonly TeacherView Idle = new(TeacherState.Idle);
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    private readonly ManualTime _time = new();
    private readonly List<string> _log = [];
    private readonly IslandControl _control;

    public IslandControlTests()
    {
        ResourceFile.Use();
        _control = new(_time, now => now());
        _control.KeyboardWanted += () => _log.Add("take");
        _control.KeyboardDone += () => _log.Add("give back");
        _control.MessageOver += () => _log.Add("problem over");
    }

    private void Teach(TeacherView view) => _control.Follow(view, Shown(view));

    private IslandView Shown(TeacherView view) => IslandLogic.Show(view, false, false, _control.IsOpen, false, new(), _control.IsTyping);

    [Fact]
    public void Resting_the_pointer_opens_it_without_the_keyboard()
    {
        _control.PointerCame();
        _time.Advance(299 * Ms);
        Assert.False(_control.IsOpen);
        _time.Advance(1 * Ms);
        Assert.True(_control.IsOpen);
        Assert.Empty(_log);
    }

    [Fact]
    public void A_pointer_on_its_way_to_somewhere_else_does_not_open_it()
    {
        _control.PointerCame();
        _time.Advance(200 * Ms);
        _control.PointerWent();
        _time.Advance(1000 * Ms);
        Assert.False(_control.IsOpen);
    }

    [Fact]
    public void Opened_by_the_pointer_it_closes_when_the_pointer_goes_but_not_for_a_slip()
    {
        _control.PointerCame();
        _time.Advance(300 * Ms);
        _control.PointerWent();
        _time.Advance(200 * Ms);
        _control.PointerCame();
        _time.Advance(2000 * Ms);
        Assert.True(_control.IsOpen);
        _control.PointerWent();
        _time.Advance(400 * Ms);
        Assert.False(_control.IsOpen);
    }

    [Fact]
    public void A_click_opens_it_with_the_keyboard_and_it_stays_open()
    {
        _control.PointerCame();
        _control.Click();
        _control.PointerWent();
        _time.Advance(60_000 * Ms);
        Assert.True(_control.IsOpen);
        Assert.Equal(["take"], _log);
    }

    [Fact]
    public void Closing_gives_the_keyboard_back_once()
    {
        _control.Click();
        _control.Close();
        _control.Close();
        Assert.False(_control.IsOpen);
        Assert.Equal(["take", "give back"], _log);
    }

    [Fact]
    public void Going_to_another_window_closes_it_and_leaves_the_keyboard_there()
    {
        _control.Click();
        _control.KeyboardLost();
        Assert.False(_control.IsOpen);
        Assert.Equal(["take"], _log);
    }

    [Theory]
    [InlineData(TeacherState.Listening)]
    [InlineData(TeacherState.Thinking)]
    public void A_question_closes_it_and_gives_the_keyboard_back(TeacherState state)
    {
        Teach(Idle);
        _control.Click();
        Teach(new(state));
        Assert.False(_control.IsOpen);
        Assert.Equal(["take", "give back"], _log);
        Teach(Idle);
        Assert.False(_control.IsOpen);
    }

    [Fact]
    public void A_question_does_not_open_it_again_afterwards_because_the_pointer_was_there()
    {
        _control.PointerCame();
        Teach(new(TeacherState.Thinking));
        _time.Advance(5000 * Ms);
        Teach(Idle);
        Assert.False(_control.IsOpen);
    }

    [Fact]
    public void When_the_microphone_cannot_be_used_it_opens_but_never_takes_the_keyboard()
    {
        Teach(new(TeacherState.Problem, Problem: TeacherProblem.NoMicrophone));
        _control.OfferTextBox();
        Assert.True(_control.IsOpen);
        Assert.Empty(_log);
    }

    [Fact]
    public void An_offered_text_box_that_nobody_uses_closes_after_8_s()
    {
        _control.OfferTextBox();
        _time.Advance(7999 * Ms);
        Assert.True(_control.IsOpen);
        _time.Advance(1 * Ms);
        Assert.False(_control.IsOpen);
    }

    [Fact]
    public void An_offered_text_box_stays_while_the_student_types()
    {
        _control.OfferTextBox();
        _control.Click();
        _time.Advance(60_000 * Ms);
        Assert.True(_control.IsOpen);
    }

    [Fact]
    public void A_problem_without_a_button_is_over_after_8_s()
    {
        Teach(new(TeacherState.Problem, Problem: TeacherProblem.NothingHeard));
        _time.Advance(7999 * Ms);
        Assert.Empty(_log);
        _time.Advance(1 * Ms);
        Assert.Equal(["problem over"], _log);
    }

    [Fact]
    public void A_problem_with_a_button_stays()
    {
        Teach(new(TeacherState.Problem, Problem: TeacherProblem.Offline, CanRetry: true));
        _time.Advance(60_000 * Ms);
        Assert.Empty(_log);
    }

    [Fact]
    public void A_problem_stays_as_long_as_the_student_is_at_it()
    {
        Teach(new(TeacherState.Problem, Problem: TeacherProblem.NoMicrophone));
        _time.Advance(5000 * Ms);
        _control.PointerCame();
        _time.Advance(60_000 * Ms);
        Assert.DoesNotContain("problem over", _log);
        _control.PointerWent();
        _time.Advance(8000 * Ms);
        Assert.Contains("problem over", _log);
    }

    [Theory]
    [InlineData(TeacherProblem.NothingHeard)]
    [InlineData(TeacherProblem.Offline)]
    public void Clicking_a_message_lets_the_student_type_and_the_message_waits_for_them(TeacherProblem problem)
    {
        var view = new TeacherView(TeacherState.Problem, Problem: problem, CanRetry: true);
        Teach(view);

        // Resting on it opens nothing one could see, but must not swallow the change that the click brings.
        _control.PointerCame();
        _time.Advance(300 * Ms);
        Assert.False(Shown(view).HasTextBox);
        var changes = 0;
        _control.Changed += () => changes++;
        _control.Click();
        Assert.True(Shown(view).HasTextBox);
        Assert.Equal(1, changes);
        _control.PointerWent();
        _time.Advance(60_000 * Ms);
        Assert.Equal(["take"], _log);

        _control.KeyboardLost();
        Assert.False(Shown(view).HasTextBox);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void When_Windows_refuses_the_keyboard_it_closes_like_an_offer_that_nobody_used()
    {
        _control.KeyboardWanted += _control.KeyboardRefused;
        _control.Click();
        Assert.True(_control.IsOpen);
        Assert.False(_control.IsTyping);
        _time.Advance(8000 * Ms);
        Assert.False(_control.IsOpen);
        Assert.Equal(["take"], _log);
    }

    [Fact]
    public void An_old_problems_time_does_not_end_the_next_one()
    {
        Teach(new(TeacherState.Problem, Problem: TeacherProblem.NothingHeard));
        _time.Advance(5000 * Ms);
        Teach(new(TeacherState.Listening));
        Teach(new(TeacherState.Problem, Problem: TeacherProblem.NothingHeard));
        _time.Advance(5000 * Ms);
        Assert.Empty(_log);
    }
}
