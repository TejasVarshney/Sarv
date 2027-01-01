using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Sarv.Windows.Sound;

/// <summary>The PC's real loudspeaker.</summary>
internal sealed class WasapiOutput : ISoundOutput
{
    /// <summary>How much sound is handed over ahead. Less would crackle on a busy PC.</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromMilliseconds(100);

    private readonly WasapiPlayer _player;
    private readonly Later _sound;

    private WasapiOutput(WasapiPlayer player, WaveFormat format)
    {
        (_player, _sound) = (player, new(format));
        player.PlaybackStopped += (_, stopped) => Stopped?.Invoke(stopped.Exception);
    }

    public event Action<Exception?>? Stopped;

    /// <summary>Windows' default device; when the student changes that, or unplugs it, Windows goes on with the new one.</summary>
    /// <remarks>Setting it up takes 120 ms. It asks for the sound only when it starts, so this can be done before there is any.</remarks>
    public static async Task<ISoundOutput> OpenAsync(WaveFormat format)
    {
        var output = new WasapiOutput(
            await new WasapiPlayerBuilder().WithSharedMode().WithDefaultDeviceStreamRouting().WithLatency((int)Ahead.TotalMilliseconds).BuildAsync().ConfigureAwait(false),
            format);
        try
        {
            output._player.Init(output._sound);
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    /// <summary>
    /// A stream without any sound in it. It is started all the same: after five seconds in which nothing plays, the
    /// loudspeaker falls asleep, and then takes half a second to wake up. See <see cref="KeptReady"/>.
    /// </summary>
    public static IDisposable Hold(string? deviceId)
    {
        using var devices = new MMDeviceEnumerator();
        var client = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console).CreateAudioClient();
        try
        {
            client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.None, Ahead.Ticks, 0, client.MixFormat, Guid.Empty);
            client.Start();
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public void Start(IWaveProvider sound)
    {
        _sound.Source = sound;
        _player.Play();
    }

    public void Dispose()
    {
        _player.Stop();
        _ = Task.Run(_player.Dispose);
    }

    /// <summary>Stands for the sound that is not made yet.</summary>
    private sealed class Later(WaveFormat format) : IWaveProvider
    {
        public IWaveProvider? Source { get; set; }

        public WaveFormat WaveFormat => format;

        public int Read(Span<byte> buffer) => Source?.Read(buffer) ?? 0;
    }
}
