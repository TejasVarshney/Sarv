namespace Sarv.Core.Speaking;

/// <param name="EnglishVoiceId">Null for the best one installed. The same for Hindi.</param>
/// <param name="Speed">1 is the voice's own speed.</param>
public sealed record SpeakingOptions(string? EnglishVoiceId, string? HindiVoiceId, double Speed);

/// <param name="Language">Such as en-IN or hi-IN.</param>
public sealed record VoiceInfo(string Id, string Name, string Language);

public interface ISpeaker : IDisposable
{
    IReadOnlyList<VoiceInfo> Voices { get; }

    /// <summary>False when no installed voice can read this text, such as Hindi without a Hindi voice.</summary>
    bool CanSpeak(string text);

    /// <summary>
    /// Called when a sentence is likely to come within seconds, so that the first one begins without a gap. Makes no
    /// sound, returns at once and lets go by itself. Safe to call often.
    /// </summary>
    void Prepare();

    /// <summary>Makes the sound without playing it, so that sentences can follow each other without a gap.</summary>
    Task<ISpokenSentence> PrepareAsync(string text, SpeakingOptions options, CancellationToken ct);
}

public interface ISpokenSentence : IDisposable
{
    TimeSpan Length { get; }

    /// <summary>
    /// Ends when the sentence was heard in full. Cancelling goes silent within 50 ms, and ends the task as cancelled.
    /// The call itself must return at once.
    /// </summary>
    /// <param name="started">Called once, when sound begins.</param>
    Task PlayAsync(Action started, CancellationToken ct);
}
