namespace Sarv.Core.Listening;

public sealed record MicrophoneInfo(string Id, string Name);

public interface IMicrophone
{
    IReadOnlyList<MicrophoneInfo> List();

    /// <summary>
    /// Called when the keys go down, so that <see cref="StartAsync"/> is quick and the first word is not lost. No sound
    /// is recorded, and nothing may show that the microphone is in use: most of the time it is just a key combination
    /// in the student's app. Returns at once, never throws, and lets go by itself when no start follows. Safe to call
    /// often.
    /// </summary>
    /// <param name="deviceId">Null for Windows' default.</param>
    void Prepare(string? deviceId);

    /// <param name="deviceId">Null for Windows' default.</param>
    /// <exception cref="MicrophoneUnavailableException">There is none, or it cannot be used now.</exception>
    Task<IRecording> StartAsync(string? deviceId, CancellationToken ct);
}

/// <summary>Sound being recorded, in memory only. Disposing without stopping throws it away.</summary>
public interface IRecording : IAsyncDisposable
{
    /// <summary>How loud it is now, from 0 to 1, about 30 times a second.</summary>
    event Action<float>? Level;

    /// <summary>Ends the recording and turns the microphone off.</summary>
    /// <returns>One channel, 16,000 samples a second, from -1 to 1.</returns>
    Task<float[]> StopAsync();
}

public enum MicrophoneProblem
{
    NoneConnected,
    BlockedByWindows,
    InUse,
    Unknown,
}

public sealed class MicrophoneUnavailableException(MicrophoneProblem problem, Exception? inner = null)
    : Exception($"The microphone cannot be used: {problem}.", inner)
{
    public MicrophoneProblem Problem => problem;
}
