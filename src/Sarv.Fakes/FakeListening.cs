using Sarv.Core.Listening;

namespace Sarv.Fakes;

public sealed class FakeTalkKey : ITalkKey
{
    public event Action<TalkKeyEvent>? Happened;

    public event Action<bool>? EscapePressed;

    public bool WatchEscape { get; set; }

    public Func<bool>? KeepsEscape { get; set; }

    public Func<bool>? LeavesEscape { get; set; }

    /// <summary>How many of the presses did not reach the student's app.</summary>
    public int KeptEscapes { get; private set; }

    public TalkShortcut Shortcut { get; set; }

    public bool Paused { get; set; }

    public void Raise(TalkKeyEvent e) => Happened?.Invoke(e);

    /// <summary>Like the real one, it says nothing while nobody watches for Esc.</summary>
    public void Escape()
    {
        if (WatchEscape && LeavesEscape?.Invoke() != true)
        {
            var isKept = KeepsEscape?.Invoke() ?? false;
            KeptEscapes += isKept ? 1 : 0;
            EscapePressed?.Invoke(isKept);
        }
    }

    public void Dispose()
    {
    }
}

public sealed class FakeMicrophone(TimeProvider time, CallLog? log = null) : IMicrophone
{
    private int _open;

    /// <summary>What the student says next.</summary>
    public float[] NextSound { get; set; } = [0.5f, -0.5f];

    /// <summary>Set to make the next start fail.</summary>
    public MicrophoneProblem? Fail { get; set; }

    public TimeSpan OpenDelay { get; set; }

    /// <summary>Like a driver that hangs: opening goes on although it was cancelled, and holds up the caller.</summary>
    public bool OpensLateWhateverIsAsked { get; set; }

    /// <summary>Like a device that was pulled out: stopping never ends.</summary>
    public bool NeverStops { get; set; }

    /// <summary>How many recordings are neither stopped nor disposed. Above zero, the microphone is on.</summary>
    public int OpenRecordings => _open;

    public FakeRecording? Latest { get; private set; }

    public IReadOnlyList<MicrophoneInfo> List() => [new("fake", "Fake microphone")];

    public void Prepare(string? deviceId) => log?.Add($"get microphone ready {deviceId ?? "default"}");

    public async Task<IRecording> StartAsync(string? deviceId, CancellationToken ct)
    {
        log?.Add($"microphone {deviceId ?? "default"}");
        if (OpensLateWhateverIsAsked)
        {
            using var opened = new ManualResetEventSlim();
            using var timer = time.CreateTimer(_ => opened.Set(), null, OpenDelay, Timeout.InfiniteTimeSpan);
            opened.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
        }
        else if (OpenDelay > TimeSpan.Zero)
        {
            await Task.Delay(OpenDelay, time, ct);
        }

        if (Fail is { } problem)
        {
            throw new MicrophoneUnavailableException(problem);
        }

        Interlocked.Increment(ref _open);
        return Latest = new FakeRecording(NextSound, () => Interlocked.Decrement(ref _open)) { NeverStops = NeverStops };
    }
}

public sealed class FakeRecording(float[] sound, Action closed) : IRecording
{
    private int _isClosed;

    public bool NeverStops { get; init; }

    public event Action<float>? Level;

    public void Hear(float level) => Level?.Invoke(level);

    public Task<float[]> StopAsync()
    {
        if (NeverStops)
        {
            return new TaskCompletionSource<float[]>().Task;
        }

        Close();
        return Task.FromResult(sound);
    }

    public ValueTask DisposeAsync()
    {
        Close();
        return default;
    }

    private void Close()
    {
        if (Interlocked.Exchange(ref _isClosed, 1) == 0)
        {
            closed();
        }
    }
}

public sealed class FakeRecognizer(TimeProvider time, CallLog? log = null) : ISpeechRecognizer
{
    /// <summary>What it understands next.</summary>
    public string NextText { get; set; } = "What is this?";

    public TimeSpan Delay { get; set; }

    /// <summary>Set to make it fail as if the model was not there.</summary>
    public bool IsMissing { get; set; }

    public Task WarmUpAsync(CancellationToken ct)
    {
        log?.Add("recognizer warm-up");
        return IsMissing ? Task.FromException(new SpeechModelMissingException("fake.bin")) : Task.CompletedTask;
    }

    public async Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct)
    {
        log?.Add("transcribe");
        var text = NextText;
        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, time, ct);
        }

        return IsMissing ? throw new SpeechModelMissingException("fake.bin") : text;
    }

    public ValueTask DisposeAsync() => default;
}
