using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;
using Sarv.Shell;
using Sarv.Shell.Logic;
using Sarv.Windows;

namespace Sarv.Proof.Whole;

/// <param name="FirstLine">Milliseconds from letting go of the key to the AI's first line. All other times are on the same clock.</param>
/// <param name="FirstSound">Null when nothing was spoken.</param>
/// <param name="NeverBegan">Drawings that were asked for and never got any ink.</param>
/// <param name="Together">For the first drawing after each sentence: how long after the sentence its ink began.</param>
internal sealed record Answered(
    string? Question, double AskedAt, double? FirstLine, double? FirstSound, IReadOnlyList<double> Together, int NeverBegan,
    IReadOnlyList<ScriptCommand> Commands, IReadOnlyList<DrawnItem> Items, TeacherView End);

/// <summary>
/// The app's real parts, made as the app makes them, over our own test page. Only the keyboard, the microphone and, if
/// wanted, the AI are replaced.
/// </summary>
internal sealed class WholeRun : IAsyncDisposable
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    private const double SameMoment = 50;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly ScriptedKey _key = new();
    private readonly RecordedVoice _voice = new();
    private readonly List<double> _shown = [];
    private Caption? _caption;

    public WholeRun(SarvFolders folders, AiChoice ai, ITutor? tutor)
    {
        Texts.Source = name => name;
        Monitor = Monitors.All().Single(m => m.IsPrimary);
        Settings = new(new() { Age = AgeBand.Adult, Quick = ai, DrawingsFollow = true });
        var made = Parts.Real(folders, Settings, new FakeBoardStage(TimeProvider.System), _key, _voice, Captures.Of);
        double Now() => _clock.Elapsed.TotalMilliseconds;
        Tutor = new(tutor ?? made.Tutor, Now);
        Speaker = new(made.Speaker, Now);
        Stage = new(made.Stage, Now);
        Ears = new(made.Recognizer, Now);
        Screen = new(made.Screen, Now);
        All = made with { Recognizer = Ears, Screen = Screen, Tutor = Tutor, Speaker = Speaker, Stage = Stage };
        Page = new(Monitor.Bounds, StageWindow.Plant);
        Teacher = All.MakeTeacher(new(All.Tutor, Settings));
        Teacher.Changed += view =>
        {
            if (view.Caption is { } caption && caption != _caption)
            {
                _caption = caption;
                _shown.Add(Now());
            }
        };
    }

    public Captures Captures { get; } = new();

    public MonitorInfo Monitor { get; }

    public RunSettings Settings { get; }

    public Parts All { get; }

    public WatchedTutor Tutor { get; }

    public WatchedEars Ears { get; }

    public WatchedScreen Screen { get; }

    public WatchedSpeaker Speaker { get; }

    public WatchedStage Stage { get; }

    public StageWindow.Remote Page { get; }

    public Teacher Teacher { get; }

    public double Now => _clock.Elapsed.TotalMilliseconds;

    /// <summary>Where the page stands now.</summary>
    public int Position { get; private set; }

    public void Scroll(int to, double seconds)
    {
        Page.Scroll(to, seconds);
        Position = to;
    }

    /// <summary>What the AI should get to see.</summary>
    public void Expect()
    {
        var map = PixelMap.For(Monitor);
        using var png = new MemoryStream(StageWindow.PlantAt(Position).ToPng(map.ImageWidth, map.ImageHeight));
        Tutor.Expected = PictureFile.Load(png);
    }

    public void Clear()
    {
        Teacher.Clear();
        WaitUntil(() => !Stage.HasDrawings, TimeSpan.FromSeconds(3));
        Thread.Sleep(400);
    }

    /// <summary>Holds the key as long as the recording takes, as the student did, and waits for the end of the answer.</summary>
    public Answered Ask(float[] voice)
    {
        Begin(voice);
        return Finish();
    }

    /// <returns>When the key was let go.</returns>
    public double Begin(float[] voice)
    {
        Expect();
        Tutor.Forget();
        Speaker.Began.Clear();
        Stage.Asked.Clear();
        Stage.Began.Clear();
        _shown.Clear();
        _voice.Next = voice;
        _key.Raise(TalkKeyEvent.Pressed);
        Thread.Sleep(200);
        _key.Raise(TalkKeyEvent.Started);
        Thread.Sleep(TimeSpan.FromSeconds(voice.Length / 16000.0));
        _released = Now;
        _key.Raise(TalkKeyEvent.Released);
        return _released;
    }

    private double _released;

    /// <summary>When each sentence and drawing of the last answer came, in ms since the key was let go.</summary>
    public string Steps { get; private set; } = "";

    public Answered Finish()
    {
        // Until it has begun to think, the view is still the one before.
        WaitUntil(() => Teacher.View.State is not (TeacherState.Idle or TeacherState.Listening), TimeSpan.FromSeconds(5));
        WaitUntil(() => Teacher.View.State is TeacherState.Idle or TeacherState.Problem, Longest);
        Thread.Sleep(100);
        var together = new List<double>();
        var before = -1;
        for (var i = 0; i < Math.Min(Stage.Asked.Count, Stage.Began.Count); i++)
        {
            // Both are told by different threads in the same moment, so the drawing may seem to come first.
            var sentence = _shown.FindLastIndex(s => s <= Stage.Asked[i] + SameMoment);
            if (sentence > before)
            {
                together.Add(Stage.Began[i] - _shown[sentence]);
                before = sentence;
            }
        }

        Steps = $"understood {Ears.To - _released:F0} (began {Ears.From - _released:F0}), picture {Screen.Ready - _released:F0}, looked at it for {Tutor.Looked:F0}; sentences {Times(_shown)}; drawings asked {Times(Stage.Asked)}; ink {Times(Stage.Began)}";
        string Times(IEnumerable<double> all) => string.Join(", ", all.Select(t => $"{t - _released:F0}"));
        // Without the time for looking, which only this check needs.
        double? Since(double? at) => at - _released - Tutor.Looked;
        return new(
            Tutor.Question, Since(Tutor.AskedAt) ?? 0, Tutor.Came.Count > 0 ? Since(Tutor.Came[0].At) : null, Speaker.Began.Count > 0 ? Since(Speaker.Began[0]) : null,
            together, Stage.Asked.Count - Stage.Began.Count, [.. Tutor.Came.Select(c => c.Command)], Stage.Items, Teacher.View);
    }

    public void Press(TalkKeyEvent what) => _key.Raise(what);

    public static bool WaitUntil(Func<bool> isSo, TimeSpan longest)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < longest; Thread.Sleep(5))
        {
            if (isSo())
            {
                return true;
            }
        }

        return false;
    }

    public async ValueTask DisposeAsync()
    {
        Page.Dispose();
        await Teacher.DisposeAsync();
        await All.DisposeAsync();
    }
}
