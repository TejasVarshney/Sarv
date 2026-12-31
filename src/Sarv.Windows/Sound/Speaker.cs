using NAudio.Wave;
using Sarv.Core.Speaking;
using Windows.Media.SpeechSynthesis;

namespace Sarv.Windows.Sound;

/// <summary>Speaks with the voices that are installed in Windows.</summary>
public sealed class Speaker : ISpeaker
{
    private const double Normal = 1;

    // What Windows' voices accept.
    private const double Slowest = 0.5;
    private const double Fastest = 6;

    /// <summary>Longer than a sentence and a pause, so that the next one follows without a gap.</summary>
    private static readonly TimeSpan ReadyFor = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly SpeechSynthesizer _voice = new();
    private readonly Func<Task<ISoundOutput>> _open;
    private readonly KeptReady _ready;
    private bool _disposed;

    public Speaker()
        : this(WasapiOutput.OpenAsync, WasapiOutput.Hold, TimeProvider.System)
    {
    }

    /// <param name="open">Opens the loudspeaker for one sentence.</param>
    /// <param name="hold">Gets it ready without a sound, until it is disposed.</param>
    internal Speaker(Func<Task<ISoundOutput>> open, Func<string?, IDisposable> hold, TimeProvider time)
    {
        _open = open;
        _ready = new KeptReady(hold, ReadyFor, time);

        // Sentences follow each other, so half a second of silence after each would be heard as a gap.
        _voice.Options.AppendedSilence = SpeechAppendedSilence.Min;
    }

    /// <summary>Asked anew each time: the student may be installing a Hindi voice right now.</summary>
    public IReadOnlyList<VoiceInfo> Voices => [.. SpeechSynthesizer.AllVoices.Select(v => new VoiceInfo(v.Id, v.DisplayName, v.Language))];

    public bool CanSpeak(string text) => VoiceChoice.For(text, Voices, new(null, null, Normal)) is not null;

    public void Prepare() => _ready.Keep(null);

    public async Task<ISpokenSentence> PrepareAsync(string text, SpeakingOptions options, CancellationToken ct)
    {
        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _ready.Keep(null);
            var chosen = VoiceChoice.For(text, Voices, options)
                ?? throw new InvalidOperationException("No installed voice can read this sentence.");
            if (_voice.Voice.Id != chosen.Id)
            {
                _voice.Voice = SpeechSynthesizer.AllVoices.First(v => v.Id == chosen.Id);
            }

            _voice.Options.SpeakingRate = double.IsFinite(options.Speed) ? Math.Clamp(options.Speed, Slowest, Fastest) : Normal;
            using var stream = await _voice.SynthesizeTextToStreamAsync(SpokenText.For(text)).AsTask(ct).ConfigureAwait(false);
            using var wave = new WaveFileReader(stream.AsStreamForRead());
            var samples = new byte[wave.Length];
            await wave.ReadExactlyAsync(samples, ct).ConfigureAwait(false);
            return new SpokenSentence(samples, wave.WaveFormat, OpenAsync);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    public void Dispose()
    {
        _ready.Dispose();
        _oneAtATime.Wait();
        if (!_disposed)
        {
            _disposed = true;
            _voice.Dispose();
        }

        _oneAtATime.Release();
    }

    private Task<ISoundOutput> OpenAsync()
    {
        _ready.Keep(null);
        return _open();
    }
}
