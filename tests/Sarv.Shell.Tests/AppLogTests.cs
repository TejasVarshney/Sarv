using System.Diagnostics;
using Sarv.Core.Ai;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public sealed class AppLogTests : IDisposable
{
    private const string Question = "Why do volcanoes erupt";
    private const string Answer = "Because magma rises";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Sarv.Shell.Tests", Guid.NewGuid().ToString("N"));

    private string PathOf => Path.Combine(_folder, "log.txt");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task A_question_never_reaches_the_log()
    {
        var log = new AppLog(PathOf, TimeProvider.System);
        Trace.Listeners.Add(log);
        try
        {
            // Providers repeat the question in their messages, and so do faults.
            await Ask(log, new([new Say(Answer)]));
            await Ask(log, new([new Say(Answer)], new AiException(AiFailure.UsageLimit, $"No more today for: {Question}")));
            await Ask(log, new([], new InvalidOperationException($"Could not read '{Question}'")));
            await Ask(log, new([new Say(Answer), new WrittenText(Answer, new(5, 5))]), breakDrawing: true);
            log.Fault(new InvalidOperationException(Question, new IOException(Answer)));
        }
        finally
        {
            Trace.Listeners.Remove(log);
        }

        var text = File.ReadAllText(PathOf);
        foreach (var word in $"{Question} {Answer}".Split(' ').Where(w => w.Length > 3))
        {
            Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Thinking", text, StringComparison.Ordinal);
        Assert.Contains("UsageLimit", text, StringComparison.Ordinal);
        Assert.Contains("A drawing failed", text, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", text, StringComparison.Ordinal);
        Assert.Contains("IOException", text, StringComparison.Ordinal);
    }

    [Fact]
    public void It_says_who_opened_the_board_and_how_long_that_took()
    {
        var log = new AppLog(PathOf, TimeProvider.System);
        log.BoardOpened(BoardWish.ByAi, TimeSpan.FromMilliseconds(240));
        log.Note(LogNote.BoardClosed);
        var text = File.ReadAllText(PathOf);
        Assert.Contains("Board opened ByAi, after 0.24 s", text, StringComparison.Ordinal);
        Assert.Contains("BoardClosed", text, StringComparison.Ordinal);
    }

    [Fact]
    public void It_says_how_long_and_loud_a_recording_was()
    {
        new AppLog(PathOf, TimeProvider.System).Recorded(TimeSpan.FromSeconds(4.52), 0.25f);
        Assert.EndsWith("Recorded 4.5 s, loudest 0.2500", File.ReadAllText(PathOf).Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void It_says_when_and_how_long()
    {
        var time = new ManualTime();
        var log = new AppLog(PathOf, time);
        log.Follow(new(TeacherState.Thinking));
        time.Advance(TimeSpan.FromMilliseconds(1300));
        log.Follow(new(TeacherState.Answering));
        log.Follow(new(TeacherState.Answering, new("Hello.", true, TimeSpan.FromSeconds(1))));
        var lines = File.ReadAllLines(PathOf);
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} Thinking$", lines[0]);
        Assert.EndsWith("Answering, after 1.3 s", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Where_it_failed_is_kept_but_not_where_the_program_was_built()
    {
        var log = new AppLog(PathOf, TimeProvider.System);
        try
        {
            throw new InvalidOperationException(Question);
        }
        catch (InvalidOperationException e)
        {
            log.Fault(e);
        }

        var text = File.ReadAllText(PathOf);
        Assert.Contains(nameof(Where_it_failed_is_kept_but_not_where_the_program_was_built), text, StringComparison.Ordinal);
        Assert.DoesNotContain(":\\", text, StringComparison.Ordinal);
    }

    [Fact]
    public void It_stays_below_1_MB_and_keeps_the_newest()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllLines(PathOf, Enumerable.Range(0, 40_000).Select(i => $"old line number {i:00000} with some more"));
        Assert.True(new FileInfo(PathOf).Length > 1 << 20);
        var log = new AppLog(PathOf, TimeProvider.System);
        log.Note(LogNote.Started);
        Assert.True(new FileInfo(PathOf).Length < 1 << 20);
        var lines = File.ReadAllLines(PathOf);
        Assert.Matches("^old line number [0-9]{5} with some more$", lines[0]);
        Assert.StartsWith("old line number 39999", lines[^2], StringComparison.Ordinal);
        Assert.EndsWith("Started", lines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_log_that_cannot_be_written_does_not_stop_the_app()
    {
        Directory.CreateDirectory(PathOf); // a folder of that name
        new AppLog(PathOf, TimeProvider.System).Note(LogNote.Started);
    }

    private static async Task Ask(AppLog log, FakeAnswer answer, bool breakDrawing = false)
    {
        var time = TimeProvider.System;
        using var stage = new FakeDrawingStage(time) { Length = TimeSpan.FromMilliseconds(5), FailOnce = breakDrawing };
        using var speaker = new FakeSpeaker(time) { Length = TimeSpan.FromMilliseconds(5) };
        var tutor = new FakeTutor(time);
        tutor.Answers.Enqueue(answer);
        await using var teacher = new Teacher(new(
            new FakeTalkKey(), new FakeMicrophone(time), new FakeRecognizer(time), new FakeScreenReader(), new FakeElementFinder(),
            speaker, stage, new FakeBoardStage(time), tutor, new FakeSettings(), time));
        var end = new TaskCompletionSource();
        teacher.Changed += log.Follow;
        teacher.Changed += v => _ = v.State is TeacherState.Idle or TeacherState.Problem && end.TrySetResult();
        teacher.Ask(Question);
        await end.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }
}
