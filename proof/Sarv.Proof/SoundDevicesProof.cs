using NAudio.CoreAudioApi;
using Sarv.Core.Speaking;
using Sarv.Windows.Sound;

namespace Sarv.Proof;

/// <summary>
/// Whether the voice reaches the device that Windows plays on, and whether the microphone hears after a pause. A sentence is
/// played there and the microphone of the same headset has to hear it. No sound is kept.
/// </summary>
internal static class SoundDevicesProof
{
    private const int Rounds = 3;
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(40);

    public static async Task<int> Run()
    {
        var report = new Report();
        Describe();
        using var speaker = new Speaker(KokoroProof.Folder);
        using var sentence = await speaker.PrepareAsync("One, two, three, four, five, six.", new SpeakingOptions(null, null, 1), default);
        for (var round = 1; round <= Rounds; round++)
        {
            await Task.Delay(Pause);
            await Listen(report, $"round {round}, after {Pause.TotalSeconds:F0} s", sentence);
            await Task.Delay(700);
            await Listen(report, $"round {round}, again", sentence);
        }

        return report.ExitCode;
    }

    private static void Describe()
    {
        using var devices = new MMDeviceEnumerator();
        foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
        {
            var standard = devices.HasDefaultAudioEndpoint(flow, Role.Console) ? devices.GetDefaultAudioEndpoint(flow, Role.Console).ID : null;
            foreach (var device in devices.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                Report.Info(device.FriendlyName, $"{device.AudioEndpointVolume.MasterVolumeLevelScalar:P0}{(device.AudioEndpointVolume.Mute ? ", MUTED" : "")}{(device.ID == standard ? ", Windows' default" : "")}");
            }
        }
    }

    /// <summary>As the app does it: the keys go down, 200 ms later it listens.</summary>
    private static async Task Listen(Report report, string name, ISpokenSentence sentence)
    {
        using var devices = new MMDeviceEnumerator();
        using var output = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
        var meter = output.AudioMeterInformation;
        string? trouble = null;
        var microphone = new Microphone();
        microphone.Prepare(null);
        await Task.Delay(200);
        await using var recording = await microphone.StartAsync(null, default);
        await Task.Delay(500);
        var (loudest, playing) = (0f, sentence.PlayAsync(() => { }, default));
        while (!playing.IsCompleted)
        {
            try
            {
                loudest = Math.Max(loudest, meter.MasterPeakValue);
            }
            catch (System.Runtime.InteropServices.COMException e)
            {
                trouble ??= $"; the meter failed with 0x{e.HResult:X8}";
            }

            await Task.Delay(20);
        }

        await playing;
        var samples = await recording.StopAsync();
        var parts = samples.Chunk(8000).Select(c => c.Max(Math.Abs)).ToList();
        var before = parts.Count > 0 ? parts[0] : 0;
        var heard = parts.Skip(1).DefaultIfEmpty().Max();
        Report.Info(name, $"zeros {samples.Count(s => s == 0) / (double)Math.Max(1, samples.Length):P0}; each half second: {string.Join(" ", parts.Select(p => p.ToString("F5")))}");
        report.Check($"{name}, played", loudest > 0.05, $"Windows' own meter of the device went up to {loudest:F2}{trouble}");
        report.Check($"{name}, heard", heard > Math.Max(0.0005, before * 3), $"{samples.Length / 16000.0:F1} s recorded; {before:F5} before, {heard:F5} while it was played");
    }
}
