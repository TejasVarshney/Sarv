using Sarv.Core.Speaking;

namespace Sarv.Fakes;

public sealed class FakeSpeaker(TimeProvider time, CallLog? log = null) : ISpeaker
{
    private int _open;

    /// <summary>How long every sentence takes.</summary>
    public TimeSpan Length { get; set; } = TimeSpan.FromSeconds(1);

    public bool HasHindiVoice { get; set; } = true;

    /// <summary>Set to make every sentence fail, as when no sound device is there.</summary>
    public bool IsBroken { get; set; }

    /// <summary>Sentences prepared and not disposed yet. The real ones hold sound in memory.</summary>
    public int OpenSentences => _open;

    public IReadOnlyList<VoiceInfo> Voices =>
        HasHindiVoice ? [new("en", "Fake English", "en-IN"), new("hi", "Fake Hindi", "hi-IN")] : [new("en", "Fake English", "en-IN")];

    public bool CanSpeak(string text) => HasHindiVoice || !text.Any(c => c is >= '\u0900' and <= '\u097F');

    public void Prepare() => log?.Add("get speaker ready");

    public Task<ISpokenSentence> PrepareAsync(string text, SpeakingOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        log?.Add($"prepare {text}");
        return IsBroken
            ? Task.FromException<ISpokenSentence>(new InvalidOperationException("There is no sound device."))
            : Task.FromResult<ISpokenSentence>(new Sentence(this, text));
    }

    public void Dispose()
    {
    }

    private sealed class Sentence : ISpokenSentence
    {
        private readonly FakeSpeaker _speaker;
        private readonly string _text;

        public Sentence(FakeSpeaker speaker, string text)
        {
            (_speaker, _text) = (speaker, text);
            Interlocked.Increment(ref speaker._open);
        }

        public TimeSpan Length => _speaker.Length;

        public async Task PlayAsync(Action started, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _speaker.Log?.Add($"say {_text}");
            started();
            try
            {
                await Task.Delay(_speaker.Length, _speaker.Time, ct);
                _speaker.Log?.Add($"said {_text}");
            }
            catch (OperationCanceledException)
            {
                _speaker.Log?.Add($"silenced {_text}");
                throw;
            }
        }

        public void Dispose() => Interlocked.Decrement(ref _speaker._open);
    }

    private TimeProvider Time => time;

    private CallLog? Log => log;
}
