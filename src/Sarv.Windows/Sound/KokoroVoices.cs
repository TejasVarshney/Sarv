using System.Runtime.InteropServices;
using Sarv.Core.Speaking;

namespace Sarv.Windows.Sound;

/// <summary>
/// Speech made by Kokoro. The model is loaded when it is first needed, and let go of after 10 minutes without a sentence,
/// because it takes 800 MB of memory.
/// </summary>
public sealed class KokoroVoices : IDisposable
{
    public const int SamplesPerSecond = 24_000;

    /// <summary>It takes 510, but hurries long before that.</summary>
    public const int MostSounds = 300;

    public const string ModelFile = "model.onnx";
    public const string SignsFile = "tokenizer.json";

    private const float Audible = 0.01f;
    private const float Loudest = 0.98f;

    private static readonly TimeSpan IdleFor = TimeSpan.FromMinutes(10);

    /// <summary>It leaves a third of a second before and half a second after each sentence, which would be heard as a gap.</summary>
    private static readonly TimeSpan Before = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan After = TimeSpan.FromMilliseconds(150);

    /// <summary>The best of each language and sex, the best first. The ids are the file names.</summary>
    private static readonly VoiceInfo[] Known =
    [
        new("af_heart", "Heart (American, female)", "en-US"),
        new("am_michael", "Michael (American, male)", "en-US"),
        new("bf_emma", "Emma (British, female)", "en-GB"),
        new("bm_george", "George (British, male)", "en-GB"),
        new("hf_alpha", "Alpha (Hindi, female)", "hi-IN"),
        new("hf_beta", "Beta (Hindi, female)", "hi-IN"),
        new("hm_omega", "Omega (Hindi, male)", "hi-IN"),
        new("hm_psi", "Psi (Hindi, male)", "hi-IN"),
    ];

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Func<string?> _findFolder;
    private readonly Func<string, IVoiceModel> _load;
    private readonly ITimer _idle;
    private IVoiceModel? _model;

    /// <summary>How many sentences are wanted now, without those for getting ready.</summary>
    private int _wanted;
    private bool _disposed;

    /// <param name="findFolder">Where the model is, or null when it is not on this PC.</param>
    public KokoroVoices(Func<string?> findFolder, TimeProvider time)
        : this(findFolder, time, folder => new KokoroModel(folder))
    {
    }

    internal KokoroVoices(Func<string?> findFolder, TimeProvider time, Func<string, IVoiceModel> load)
    {
        (_findFolder, _load) = (findFolder, load);
        _idle = time.CreateTimer(_ => _ = ReleaseAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public IReadOnlyList<VoiceInfo> Voices => _findFolder() is { } folder ? In(folder) : [];

    public static bool IsOne(string id) => Known.Any(v => v.Id == id);

    public static string FileOf(string folder, string voice) => Path.Combine(folder, voice + ".bin");

    /// <summary>None unless everything they need is there.</summary>
    public static IReadOnlyList<VoiceInfo> In(string folder) =>
        File.Exists(Path.Combine(folder, ModelFile)) && File.Exists(Path.Combine(folder, SignsFile)) ? [.. Known.Where(v => File.Exists(FileOf(folder, v.Id)))] : [];

    /// <summary>Loads it and has it speak once, unheard, for both languages. The first real sentence is not slowed down then. It gives way to those that are wanted meanwhile.</summary>
    public async Task WarmUpAsync()
    {
        if (_model is not null)
        {
            return;
        }

        foreach (var (language, text) in new[] { ("en", "This is the first one."), ("hi", "यह पहला है।") })
        {
            while (Volatile.Read(ref _wanted) > 0)
            {
                // Its turn comes after all that wait already.
                await _oneAtATime.WaitAsync().ConfigureAwait(false);
                _oneAtATime.Release();
                await Task.Yield();
            }

            if (Voices.FirstOrDefault(v => v.Language.StartsWith(language, StringComparison.Ordinal)) is { } voice)
            {
                await MakeAsync(text, voice.Id, 1, default).ConfigureAwait(false);
            }
        }
    }

    /// <summary>16 bits, one channel, <see cref="SamplesPerSecond"/>.</summary>
    /// <param name="voice">The id of one of <see cref="Voices"/>.</param>
    /// <param name="speed">1 is the voice's own speed.</param>
    public async Task<byte[]> SpeakAsync(string text, string voice, double speed, CancellationToken ct)
    {
        Interlocked.Increment(ref _wanted);
        try
        {
            return await MakeAsync(text, voice, speed, ct).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _wanted);
        }
    }

    public void Dispose()
    {
        _oneAtATime.Wait();
        _disposed = true;
        _idle.Dispose();
        _model?.Dispose();
        _model = null;
        _oneAtATime.Release();
    }

    /// <summary>Cut where one would breathe: after a mark, else between words. The parts together are the whole text.</summary>
    internal static (string First, string Second)? Halves(string text)
    {
        var middle = text.Length / 2;
        var spaces = Enumerable.Range(1, Math.Max(0, text.Length - 2)).Where(i => char.IsWhiteSpace(text[i])).ToList();
        if (spaces.Count == 0)
        {
            return null;
        }

        // A mark counts for as much as a quarter of the text.
        var at = spaces.MinBy(i => Math.Abs(i - middle) - (char.IsPunctuation(text[i - 1]) ? text.Length / 4 : 0));
        return (text[..at], text[at..]);
    }

    /// <summary>Without the silence around it, and never so loud that it is cut off.</summary>
    internal static byte[] Tidy(ReadOnlySpan<float> made)
    {
        var (first, last) = (made.IndexOfAnyExceptInRange(-Audible, Audible), made.LastIndexOfAnyExceptInRange(-Audible, Audible));
        if (first < 0)
        {
            return [];
        }

        var from = Math.Max(0, first - Samples(Before));
        var to = Math.Min(made.Length, last + 1 + Samples(After));
        var peak = 0f;
        foreach (var sample in made[from..to])
        {
            peak = Math.Max(peak, Math.Abs(sample));
        }

        var loudness = Math.Min(1, Loudest / peak) * short.MaxValue;
        var tidy = new byte[(to - from) * sizeof(short)];
        var samples = MemoryMarshal.Cast<byte, short>(tidy.AsSpan());
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(made[from + i] * loudness);
        }

        return tidy;
    }

    private async Task<byte[]> MakeAsync(string text, string voice, double speed, CancellationToken ct)
    {
        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _idle.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return await Task.Run(() => Speak(SpokenText.For(text), voice, (float)speed, ct), ct).ConfigureAwait(false);
        }
        finally
        {
            if (!_disposed)
            {
                _idle.Change(IdleFor, Timeout.InfiniteTimeSpan);
            }

            _oneAtATime.Release();
        }
    }

    private static int Samples(TimeSpan length) => (int)(length.TotalSeconds * SamplesPerSecond);

    private byte[] Speak(string text, string voice, float speed, CancellationToken ct)
    {
        _model ??= _load(_findFolder() ?? throw new FileNotFoundException("The voice model is not on this PC."));
        return [.. Parts(_model, text, voice).SelectMany(part => Tidy(_model.Speak(part, voice, speed, ct)))];
    }

    private static IEnumerable<string> Parts(IVoiceModel model, string text, string voice) =>
        model.CountSounds(text, voice) > MostSounds && Halves(text) is var (first, second)
            ? Parts(model, first, voice).Concat(Parts(model, second, voice))
            : [text];

    private async Task ReleaseAsync()
    {
        await _oneAtATime.WaitAsync().ConfigureAwait(false);
        _model?.Dispose();
        _model = null;
        _oneAtATime.Release();
    }
}
