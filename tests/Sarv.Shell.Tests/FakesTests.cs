using Sarv.Core.Script;
using Sarv.Core.Teaching;
using Sarv.Fakes;

namespace Sarv.Shell.Tests;

public class FakesTests
{
    /// <summary>The island is built against this before the real parts exist.</summary>
    [Fact]
    public async Task A_teacher_runs_on_fakes_and_the_real_clock()
    {
        var time = TimeProvider.System;
        using var stage = new FakeDrawingStage(time) { Length = TimeSpan.FromMilliseconds(20) };
        using var speaker = new FakeSpeaker(time) { Length = TimeSpan.FromMilliseconds(20) };
        var tutor = new FakeTutor(time);
        tutor.Answers.Enqueue(new([new Say("Hello."), new Circle(new(5, 5), 2, 2, null, null)]));
        await using var teacher = new Teacher(new(
            new FakeTalkKey(), new FakeMicrophone(time), new FakeRecognizer(time), new FakeScreenReader(), new FakeElementFinder(),
            speaker, stage, new FakeBoardStage(time), tutor, new FakeSettings(), time));
        var idle = new TaskCompletionSource();
        teacher.Changed += v => _ = v.State == TeacherState.Idle && idle.TrySetResult();

        teacher.Ask("Hi");

        await idle.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Single(stage.Items);
    }
}
