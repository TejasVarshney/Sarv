namespace Sarv.Core.Listening;

/// <summary>Turns speech into text. Both methods fail with <see cref="SpeechModelMissingException"/> when there is no model.</summary>
public interface ISpeechRecognizer : IAsyncDisposable
{
    /// <summary>Gets ready, so that the next sentence is quick. Safe to call often, also during a transcription.</summary>
    Task WarmUpAsync(CancellationToken ct);

    /// <summary>The words that were said, or empty text if none were.</summary>
    /// <param name="mono16k">One channel, 16,000 samples a second, from -1 to 1.</param>
    Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct);
}

/// <summary>The chosen speech model is not on this PC.</summary>
public sealed class SpeechModelMissingException(string file) : Exception($"The speech model {file} was not found.");
