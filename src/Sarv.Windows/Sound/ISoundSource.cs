namespace Sarv.Windows.Sound;

/// <param name="mono16k">Valid only during the call.</param>
/// <param name="heardUntil">When the last of these samples was in the air, on the clock of <see cref="System.Diagnostics.Stopwatch"/>.</param>
internal delegate void SoundHeard(ReadOnlySpan<short> mono16k, TimeSpan heardUntil);

/// <summary>An open microphone. Disposing turns it off, also from inside its own events.</summary>
internal interface ISoundSource : IDisposable
{
    event SoundHeard? Heard;

    /// <summary>It stopped by itself, for example because it was unplugged.</summary>
    event Action<Exception?>? Ended;

    void Start();
}
