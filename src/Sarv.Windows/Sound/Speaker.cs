using System.Diagnostics;
using NAudio.Wave;
using Sarv.Core.Speaking;
using Windows.Media.SpeechSynthesis;

namespace Sarv.Windows.Sound;

/// <summary>Speaks with the voices of Kokoro, or with those that are installed in Windows when it is missing or fails.</summary>
public sealed class Speaker : ISpeaker
{
    private const double Normal = 1;

    // What Windows' voices accept.
    private const double Slowest = 0.5;
    private const double Fastest = 6;

    /// <summary>It swallows words when it is faster.</summary>
    private const double FastestKokoro = 2;

    private static readonly WaveFormat KokoroFormat = new(KokoroVoices.SamplesPerSecond, 16, 1);

    /// <summary>Longer than a sentence and a pause, so that the next one follows without a gap.</summary>
    private static readonly TimeSpan ReadyFor = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly SpeechSynthesizer _voice = new();
    private readonly Func<WaveFormat, Task<ISoundOutput>> _open;
    private readonly KeptReady _ready;
    private readonly SpareOutput _spare;
    private readonly KokoroVoices _kokoro;
    private bool _disposed;

    /// <param name="findKokoro">The folder with the Kokoro model, or null when it is not on this PC.</param>
    public Speaker(Func<string?> findKokoro)
        : this(WasapiOutput.OpenAsync, WasapiOutput.Hold, TimeProvider.System, new(findKokoro, TimeProvider.System))
    {
    }

    /// <param name="open">Sets up the loudspeaker for one sentence in this format.</param>
    /// <param name="hold">Gets it ready without a sound, until it is disposed.</param>
    internal Speaker(Func<WaveFormat, Task<ISoundOutput>> open, Func<string?, IDisposable> hold, TimeProvider time, KokoroVoices? kokoro = null)
    {
        _open = open;
        _kokoro = kokoro ?? new(() => null, time);
        _ready = new KeptReady(hold, ReadyFor, time);
        _spare = new SpareOutput(() => open(KokoroFormat), ReadyFor, time);

        // Sentences follow each other, so half a second of silence after each would be heard as a gap.
        _voice.Options.AppendedSilence = SpeechAppendedSilence.Min;
    }

    /// <summary>Asked anew each time: the student may be installing a Hindi voice right now.</summary>
    public IReadOnlyList<VoiceInfo> Voices => [.. _kokoro.Voices, .. SpeechSynthesizer.AllVoices.Select(v => new VoiceInfo(v.Id, v.DisplayName, v.Language))];

    public bool CanSpeak(string text) => VoiceChoice.For(text, Voices, new(null, null, Normal)) is not null;

    public void Prepare()
    {
        _ready.Keep(null);
        _ = Task.Run(async () =>
        {
            try
            {
                // Windows takes a moment when it is asked for its voices for the first time.
                _ = Voices;
                await _kokoro.WarmUpAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // The first sentence tries again, and has Windows' voices to fall back on.
                Trace.TraceWarning($"Kokoro could not be got ready: {e}");
            }
        });
    }

    public async Task<ISpokenSentence> PrepareAsync(string text, SpeakingOptions options, CancellationToken ct)
    {
        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _ready.Keep(null);
            var voices = Voices;
            var chosen = VoiceChoice.For(text, voices, options);
            if (chosen is not null && KokoroVoices.IsOne(chosen.Id))
            {
                try
                {
                    // Meanwhile, for both take a while.
                    _spare.Keep();
                    var speed = double.IsFinite(options.Speed) ? Math.Clamp(options.Speed, Slowest, FastestKokoro) : Normal;
                    var made = await _kokoro.SpeakAsync(text, chosen.Id, speed, ct).ConfigureAwait(false);
                    return new SpokenSentence(made, KokoroFormat, OpenForKokoroAsync);
                }
                catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
                {
                    Trace.TraceWarning($"Kokoro could not read a sentence: {e}");
                    chosen = VoiceChoice.For(text, [.. voices.Where(v => !KokoroVoices.IsOne(v.Id))], options);
                }
            }

            if (chosen is null)
            {
                throw new InvalidOperationException("No voice on this PC can read this sentence.");
            }

            if (_voice.Voice.Id != chosen.Id)
            {
                _voice.Voice = SpeechSynthesizer.AllVoices.First(v => v.Id == chosen.Id);
            }

            _voice.Options.SpeakingRate = double.IsFinite(options.Speed) ? Math.Clamp(options.Speed, Slowest, Fastest) : Normal;
            using var stream = await _voice.SynthesizeTextToStreamAsync(SpokenText.For(text)).AsTask(ct).ConfigureAwait(false);
            using var wave = new WaveFileReader(stream.AsStreamForRead());
            var samples = new byte[wave.Length];
            await wave.ReadExactlyAsync(samples, ct).ConfigureAwait(false);
            var format = wave.WaveFormat;
            return new SpokenSentence(samples, format, () => OpenAsync(format));
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    public void Dispose()
    {
        _ready.Dispose();
        _spare.Dispose();
        _oneAtATime.Wait();
        if (!_disposed)
        {
            _disposed = true;
            _voice.Dispose();
            _kokoro.Dispose();
        }

        _oneAtATime.Release();
    }

    private Task<ISoundOutput> OpenForKokoroAsync()
    {
        _ready.Keep(null);
        return _spare.Take() ?? _open(KokoroFormat);
    }

    private Task<ISoundOutput> OpenAsync(WaveFormat format)
    {
        _ready.Keep(null);
        return _open(format);
    }
}
