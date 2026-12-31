using Sarv.Core.Speaking;

namespace Sarv.Fakes;

public sealed class FakeSpeaker(TimeProvider time, CallLog? log = null) : ISpeaker
{
    /// <summary>How long every sentence takes.</summary>
    public TimeSpan Length { get; set; } = TimeSpan.FromSeconds(1);

    public bool HasHindiVoice { get; set; } = true;

    /// <summary>Set to make every sentence fail, as when no sound device is there.</summary>
    public bool IsBroken { get; set; }

    public IReadOnlyList<VoiceInfo> Voices =>
        HasHindiVoice ? [new("en", "Fake English", "en-IN"), new("hi", "Fake Hindi", "hi-IN")] : [new("en", "Fake English", "en-IN")];

    public bool CanSpeak(string text) => HasHindiVoice || !text.Any(c => c is >= '\u0900' and <= '\u097F');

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

    private sealed class Sentence(FakeSpeaker speaker, string text) : ISpokenSentence
    {
        private readonly TimeProvider _time = speaker.Time;

        public async Task PlayAsync(Action started, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            speaker.Log?.Add($"say {text}");
            started();
            try
            {
                await Task.Delay(speaker.Length, _time, ct);
                speaker.Log?.Add($"said {text}");
            }
            catch (OperationCanceledException)
            {
                speaker.Log?.Add($"silenced {text}");
                throw;
            }
        }

        public void Dispose()
        {
        }
    }

    private TimeProvider Time => time;

    private CallLog? Log => log;
}
