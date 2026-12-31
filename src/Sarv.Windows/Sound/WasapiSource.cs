using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Sarv.Windows.Sound;

/// <summary>A real microphone.</summary>
internal sealed class WasapiSource : ISoundSource
{
    /// <summary>PKEY_Device_EnumeratorName: how the device is connected, such as USB or BTHENUM.</summary>
    private static readonly PropertyKey Connection = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 24);

    private const int NotFound = unchecked((int)0x80070490);

    /// <summary>Sound comes in pieces of half this length, so the level moves smoothly.</summary>
    private const int BufferMilliseconds = 40;

    private readonly WasapiRecorder _recorder;

    private WasapiSource(WasapiRecorder recorder)
    {
        _recorder = recorder;
        recorder.DataAvailable += (data, _, _, takenAt) =>
        {
            var samples = MemoryMarshal.Cast<byte, short>(data);
            Heard?.Invoke(samples, new TimeSpan(takenAt) + TimeSpan.FromSeconds((double)samples.Length / Microphone.SamplesPerSecond));
        };
        recorder.RecordingStopped += (_, stopped) => Ended?.Invoke(stopped.Exception);
    }

    public event SoundHeard? Heard;

    public event Action<Exception?>? Ended;

    /// <summary>
    /// Opens the microphone itself, not Windows' "follow the default device", which once failed for no reason and once took
    /// over a second to turn off. A microphone that is unplugged ends the recording instead.
    /// </summary>
    public static Task<ISoundSource> OpenAsync(string? deviceId) => Task.FromResult<ISoundSource>(new WasapiSource(
        new WasapiRecorderBuilder().WithDevice(Find(deviceId)).WithSharedMode().WithFormat(Microphone.Format).WithBufferLength(BufferMilliseconds).Build()));

    /// <summary>
    /// A stream that is never started. While it exists, Windows opens another one in 20 ms instead of 200. Not for
    /// Bluetooth, where opening one can switch the headset to call quality.
    /// </summary>
    public static IDisposable Hold(string? deviceId)
    {
        var device = Find(deviceId);
        if (MayBeBluetooth(device.Properties.Contains(Connection) ? device.Properties[Connection].Value as string : null))
        {
            throw new NotSupportedException("Bluetooth microphones are not got ready ahead of time.");
        }

        var client = device.CreateAudioClient();
        try
        {
            client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality,
                TimeSpan.FromMilliseconds(BufferMilliseconds).Ticks, 0, Microphone.Format, Guid.Empty);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    internal static bool MayBeBluetooth(string? connection) =>
        string.IsNullOrEmpty(connection) || connection.StartsWith("BTH", StringComparison.OrdinalIgnoreCase);

    private static MMDevice Find(string? deviceId)
    {
        using var devices = new MMDeviceEnumerator();
        if (deviceId is not null)
        {
            return devices.GetDevice(deviceId);
        }

        return devices.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Console)
            ? devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console)
            : throw new COMException("No microphone is connected.", NotFound);
    }

    public void Start() => _recorder.StartRecording();

    /// <summary>The microphone is off at once; Windows takes another 100 ms to let go of it, which nobody has to wait for.</summary>
    public void Dispose()
    {
        _recorder.StopRecording();
        _ = Task.Run(_recorder.Dispose);
    }
}
