using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Sarv.Windows.Sound;

/// <summary>The PC's real loudspeaker.</summary>
internal sealed class WasapiOutput : ISoundOutput
{
    /// <summary>How much sound is handed over ahead. Less would crackle on a busy PC.</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromMilliseconds(100);

    private readonly WasapiPlayer _player;

    private WasapiOutput(WasapiPlayer player)
    {
        _player = player;
        player.PlaybackStopped += (_, stopped) => Stopped?.Invoke(stopped.Exception);
    }

    public event Action<Exception?>? Stopped;

    /// <summary>Windows' default device; when the student changes that, or unplugs it, Windows goes on with the new one.</summary>
    public static async Task<ISoundOutput> OpenAsync() => new WasapiOutput(await new WasapiPlayerBuilder()
        .WithSharedMode().WithDefaultDeviceStreamRouting().WithLatency((int)Ahead.TotalMilliseconds).BuildAsync().ConfigureAwait(false));

    /// <summary>A stream that is never started. See <see cref="KeptReady"/>.</summary>
    public static IDisposable Hold(string? deviceId)
    {
        using var devices = new MMDeviceEnumerator();
        var client = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console).CreateAudioClient();
        try
        {
            client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.None, Ahead.Ticks, 0, client.MixFormat, Guid.Empty);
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
        _player.Init(sound);
        _player.Play();
    }

    public void Dispose()
    {
        _player.Stop();
        _ = Task.Run(_player.Dispose);
    }
}
