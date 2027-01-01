using System.Runtime.CompilerServices;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Speaking;
using Sarv.Core.Teaching;
using Sarv.Core.Geometry;
using Sarv.Core.Settings;
using Sarv.Windows;

namespace Sarv.Proof.Whole;

/// <summary>The student's keys, pressed by this program. No key of the keyboard is touched.</summary>
internal sealed class ScriptedKey : ITalkKey
{
    public event Action<TalkKeyEvent>? Happened;

    public event Action<bool>? EscapePressed;

    public bool WatchEscape { get; set; }

    public Func<bool>? KeepsEscape { get; set; }

    public Func<bool>? LeavesEscape { get; set; }

    public TalkShortcut Shortcut { get; set; }

    public bool Paused { get; set; }

    public void Raise(TalkKeyEvent what) => Happened?.Invoke(what);

    public void Escape() => EscapePressed?.Invoke(KeepsEscape?.Invoke() ?? false);

    public void Dispose()
    {
    }
}

/// <summary>Hears one of the owner's recordings of the five questions. The real microphone stays off.</summary>
internal sealed class RecordedVoice : IMicrophone
{
    public float[] Next { get; set; } = [];

    public IReadOnlyList<MicrophoneInfo> List() => [];

    public void Prepare(string? deviceId)
    {
    }

    public Task<IRecording> StartAsync(string? deviceId, CancellationToken ct) => Task.FromResult<IRecording>(new Recording(Next));

    private sealed class Recording(float[] sound) : IRecording
    {
        public event Action<float>? Level
        {
            add { }
            remove { }
        }

        public Task<float[]> StopAsync() => Task.FromResult(sound);

        public ValueTask DisposeAsync() => default;
    }
}

/// <summary>Settings in memory, for one run.</summary>
internal sealed class RunSettings(SarvSettings start) : ISettingsStore
{
    public SarvSettings Current { get; private set; } = start;

    public event Action<SarvSettings>? Changed;

    public void Save(SarvSettings settings)
    {
        Current = settings;
        Changed?.Invoke(settings);
    }
}

/// <summary>Something other than our test picture was on the screen. Nothing was sent.</summary>
internal sealed class NotOurPictureException() : Exception("Something else is on the screen. Nothing was sent.");

/// <summary>
/// Stands right before the tutor, looks at the very picture that would be sent, and lets nothing through but our own.
/// </summary>
internal sealed class WatchedTutor(ITutor inner, Func<double> now) : ITutor
{
    /// <summary>The picture as the AI should get it.</summary>
    public CapturedFrame? Expected { get; set; }

    /// <summary>Called when the AI has the question and thinks.</summary>
    public Action? Asked { get; set; }

    public bool WasStopped { get; private set; }

    public string? Question { get; private set; }

    public double? AskedAt { get; private set; }

    /// <summary>How long looking at the picture took. The app itself does not do that, so it is not the app's time.</summary>
    public double Looked { get; private set; }

    public List<(double At, ScriptCommand Command)> Came { get; private set; } = [];

    public void Forget() => (Came, AskedAt, Question) = ([], null, null);

    public Task PrepareAsync(bool forBoard, CancellationToken ct) => inner.PrepareAsync(forBoard, ct);

    public async IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, [EnumeratorCancellation] CancellationToken ct)
    {
        var came = now();
        using var png = new MemoryStream(question.Picture.Image.Png);
        if (Expected is not { } expected || !OurPicture.IsOurPicture(PictureFile.Load(png), expected))
        {
            WasStopped = true;
            throw new NotOurPictureException();
        }

        (Question, AskedAt) = (question.Text, now());
        Looked = AskedAt.Value - came;
        Asked?.Invoke();
        await foreach (var command in inner.AskAsync(question, ct))
        {
            Came.Add((now(), command));
            yield return command;
        }
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}

/// <summary>Writes down when the words were understood.</summary>
internal sealed class WatchedEars(ISpeechRecognizer inner, Func<double> now) : ISpeechRecognizer
{
    public double From { get; private set; }

    public double To { get; private set; }

    public Task WarmUpAsync(CancellationToken ct) => inner.WarmUpAsync(ct);

    public async Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct)
    {
        From = now();
        var text = await inner.TranscribeAsync(mono16k, ct);
        To = now();
        return text;
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}

/// <summary>Writes down when the picture was ready.</summary>
internal sealed class WatchedScreen(IScreenReader inner, Func<double> now) : IScreenReader
{
    public double Ready { get; private set; }

    public void Prepare() => inner.Prepare();

    public MonitorInfo PointedAt() => inner.PointedAt();

    public Task<ScreenPicture> TakeAsync(CancellationToken ct) => Noted(inner.TakeAsync(ct));

    public Task<ScreenPicture> TakeAsync(MonitorInfo monitor, CancellationToken ct) => Noted(inner.TakeAsync(monitor, ct));

    public void Dispose() => inner.Dispose();

    private async Task<ScreenPicture> Noted(Task<ScreenPicture> taking)
    {
        var picture = await taking;
        Ready = now();
        return picture;
    }
}

/// <summary>Writes down when each sentence is heard, and when it falls silent.</summary>
internal sealed class WatchedSpeaker(ISpeaker inner, Func<double> now) : ISpeaker
{
    public List<double> Began { get; } = [];

    public double? Silent { get; private set; }

    public bool IsSpeaking { get; private set; }

    public IReadOnlyList<VoiceInfo> Voices => inner.Voices;

    public bool CanSpeak(string text) => inner.CanSpeak(text);

    public void Prepare() => inner.Prepare();

    public async Task<ISpokenSentence> PrepareAsync(string text, SpeakingOptions options, CancellationToken ct) =>
        new Sentence(this, await inner.PrepareAsync(text, options, ct));

    public void Dispose() => inner.Dispose();

    private sealed class Sentence(WatchedSpeaker speaker, ISpokenSentence inner) : ISpokenSentence
    {
        public TimeSpan Length => inner.Length;

        public async Task PlayAsync(Action started, CancellationToken ct)
        {
            try
            {
                await inner.PlayAsync(() =>
                {
                    speaker.Began.Add(speaker.Now());
                    speaker.IsSpeaking = true;
                    started();
                }, ct);
            }
            finally
            {
                (speaker.Silent, speaker.IsSpeaking) = (speaker.Now(), false);
            }
        }

        public void Dispose() => inner.Dispose();
    }

    private double Now() => now();
}

/// <summary>Writes down when each drawing was asked for, and when its first ink came.</summary>
internal sealed class WatchedStage : IDrawingStage
{
    private readonly IDrawingStage _inner;
    private readonly Func<double> _now;
    private readonly object _gate = new();
    private int _seen;

    public WatchedStage(IDrawingStage inner, Func<double> now)
    {
        (_inner, _now) = (inner, now);
        inner.Changed += Look;
    }

    public event Action? Changed
    {
        add => _inner.Changed += value;
        remove => _inner.Changed -= value;
    }

    public List<double> Asked { get; } = [];

    public List<double> Began { get; } = [];

    public bool HasDrawings => _inner.HasDrawings;

    public bool Hidden
    {
        get => _inner.Hidden;
        set => _inner.Hidden = value;
    }

    public IReadOnlyList<DrawnItem> Items => _inner.Items;

    public void Begin(Guid answer, ScreenPicture picture) => _inner.Begin(answer, picture);

    public Task DrawAsync(Guid answer, ScriptCommand command, CancellationToken ct)
    {
        Asked.Add(_now());
        return _inner.DrawAsync(answer, command, ct);
    }

    public void End(Guid answer) => _inner.End(answer);

    public bool IsUnmoved(Guid answer, RectD area) => _inner.IsUnmoved(answer, area);

    public void UndoLast() => _inner.UndoLast();

    public void Remove(Guid answer) => _inner.Remove(answer);

    public void Clear() => _inner.Clear();

    public void Dispose() => _inner.Dispose();

    private void Look()
    {
        var count = _inner.Items.Count;
        lock (_gate)
        {
            for (; _seen < count; _seen++)
            {
                Began.Add(_now());
            }

            _seen = count;
        }
    }
}

/// <summary>Counts how often a monitor is opened for reading, how many are open now, and how many pictures came.</summary>
internal sealed class Captures
{
    private int _open;
    private int _opened;
    private int _pictures;

    public int Open => _open;

    public int Opened => _opened;

    public int Pictures => _pictures;

    public IFrameSource Of(MonitorInfo monitor) => new Counted(this, new GraphicsCaptureFrameSource(monitor));

    private sealed class Counted : IFrameSource
    {
        private readonly Captures _all;
        private readonly IFrameSource _inner;
        private int _isClosed;

        public Counted(Captures all, IFrameSource inner)
        {
            (_all, _inner) = (all, inner);
            Interlocked.Increment(ref all._open);
            Interlocked.Increment(ref all._opened);
        }

        public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
        {
            var status = _inner.TryNext(timeout, out frame);
            if (frame is not null)
            {
                Interlocked.Increment(ref _all._pictures);
            }

            return status;
        }

        public void Recycle(CapturedFrame frame) => _inner.Recycle(frame);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isClosed, 1) == 0)
            {
                Interlocked.Decrement(ref _all._open);
            }

            _inner.Dispose();
        }
    }
}
