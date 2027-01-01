using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;

namespace Sarv.Core.Tests.Teaching;

/// <summary>A teacher with fakes for everything around it, and a clock that the test moves.</summary>
internal sealed class Lesson : IAsyncDisposable
{
    public static readonly Circle Nucleus = new(new(100, 100), 20, 10, "Nucleus", null);
    public static readonly BoardText Cells = new(BoardTextKind.Heading, "Cells");
    public static readonly BoardText Small = new(BoardTextKind.Note, "Cells are small");
    public static readonly Box Wall = new(new(300, 100, 50, 50), false, "Wall", null);

    private readonly List<TeacherView> _views = [];

    public Lesson(SarvSettings? settings = null)
    {
        Settings = new(settings);
        (Microphone, Recognizer, Screen) = (new(Time, Log), new(Time, Log), new(Log));
        (Speaker, Stage, Board, Tutor) = (new(Time, Log), new(Time, Log), new(Time, Log), new(Time, Log));
        Teacher = new(new(Key, Microphone, Recognizer, Screen, Elements, Speaker, Stage, Board, Tutor, Settings, Time));
        Teacher.Changed += v =>
        {
            lock (_views)
            {
                _views.Add(v);
            }
        };
    }

    public FakeSettings Settings { get; }

    public ManualTime Time { get; } = new();

    public CallLog Log { get; } = new();

    public FakeTalkKey Key { get; } = new();

    public FakeMicrophone Microphone { get; }

    public FakeRecognizer Recognizer { get; }

    public FakeScreenReader Screen { get; }

    public FakeElementFinder Elements { get; } = new();

    public FakeSpeaker Speaker { get; }

    public FakeDrawingStage Stage { get; }

    public FakeBoardStage Board { get; }

    public FakeTutor Tutor { get; }

    public Teacher Teacher { get; }

    public IReadOnlyList<TeacherView> Views
    {
        get
        {
            lock (_views)
            {
                return [.. _views];
            }
        }
    }

    /// <summary>The states in order, each once however often its caption changed.</summary>
    public IEnumerable<TeacherState> States
    {
        get
        {
            var states = Views.Select(v => v.State).ToList();
            return states.Where((s, i) => i == 0 || states[i - 1] != s);
        }
    }

    public static Task SettleAsync() => Task.Delay(60);

    public async Task SpeakAsync(bool waitForMicrophone = true)
    {
        Key.Raise(TalkKeyEvent.Pressed);
        Key.Raise(TalkKeyEvent.Started);
        await UntilAsync(() => Teacher.View.State == TeacherState.Listening && (!waitForMicrophone || Microphone.OpenRecordings == 1));
        Key.Raise(TalkKeyEvent.Released);
    }

    /// <summary>An answer that is speaking its first sentence and drawing.</summary>
    public async Task StartAnswerAsync()
    {
        Tutor.Answers.Enqueue(new([new Say("One."), Nucleus, new Say("Two."), Wall]));
        var before = Log.Count("draw");
        Teacher.Ask("What?");
        await UntilAsync(() => Log.Count("draw") > before);
    }

    /// <summary>A board that a question opened, with one more block on it, and nothing going on.</summary>
    public async Task OpenBoardAsync()
    {
        Tutor.Answers.Enqueue(new([Cells]));
        var before = Board.Sight.Blocks.Count;
        Teacher.Ask("Explain cells in depth");
        await RunAsync(() => Board.IsOpen && Board.Sight.Blocks.Count > before && Teacher.View.State == TeacherState.Idle);
    }

    public Task RunUntilIdleAsync() => RunAsync(() => Teacher.View.State == TeacherState.Idle && Log.Count("ask") > 0 && Stage.OpenAnswers == 0);

    /// <summary>Lets time pass until this is so.</summary>
    public async Task RunAsync(Func<bool> done, double step = 100)
    {
        for (var i = 0; i < 1000 && !done(); i++)
        {
            await Task.Delay(1);
            Time.Advance(TimeSpan.FromMilliseconds(step));
        }

        Assert.True(done(), $"It never came to that. View: {Teacher.View}. Log: {string.Join(" | ", Log.Calls)}");
    }

    /// <summary>Waits until this is so while the clock stands still.</summary>
    public async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++)
        {
            await Task.Delay(2);
        }

        Assert.True(done(), $"It never came to that. View: {Teacher.View}. Log: {string.Join(" | ", Log.Calls)}");
    }

    public void InOrder(params string[] calls)
    {
        var places = calls.Select(Log.IndexOf).ToList();
        Assert.True(places[0] >= 0 && places.Zip(places.Skip(1)).All(p => p.First < p.Second), string.Join(" | ", Log.Calls));
    }

    public ValueTask DisposeAsync() => Teacher.DisposeAsync();
}
