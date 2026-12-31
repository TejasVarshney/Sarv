using NAudio.Wave;

namespace Sarv.Windows.Sound;

/// <summary>An open loudspeaker or headset. Disposing makes it silent at once.</summary>
internal interface ISoundOutput : IDisposable
{
    /// <summary>All was played (null), or the device failed, for example because it was unplugged.</summary>
    event Action<Exception?>? Stopped;

    void Start(IWaveProvider sound);
}
