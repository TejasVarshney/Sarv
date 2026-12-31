using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Sarv.Proof;

/// <summary>Records the owner's sentences and times how fast each speech model reads them.</summary>
internal static class SpeechProof
{
    private const int SamplesPerSecond = 16_000;
    private const int RecordSeconds = 5;

    /// <summary>In .tools, next to the models, which git ignores.</summary>
    private static string Folder => Path.Combine(Path.GetDirectoryName(Models)!, "recordings");

    private static string Models => Environment.GetEnvironmentVariable("SARV_MODELS")
        ?? throw new InvalidOperationException("Run . .\\tools\\dev.ps1 first.");

    /// <summary>Records each named sentence in turn, starting when the person presses Enter.</summary>
    public static int Record(string[] names)
    {
        Directory.CreateDirectory(Folder);
        using var devices = new MMDeviceEnumerator();
        using (var microphone = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications))
        {
            Console.WriteLine($"Microphone: {microphone.FriendlyName}");
        }

        foreach (var name in names)
        {
            Console.WriteLine();
            Console.WriteLine($"[{name}]  Press Enter, then speak. It records for {RecordSeconds} seconds.");
            Console.ReadLine();
            var loudest = RecordOne(Path.Combine(Folder, name + ".wav"));
            Console.WriteLine(loudest < 0.02
                ? "Very quiet: the microphone may be muted. Please run this one again."
                : $"Saved. Loudest moment {loudest:P0}.");
        }

        return 0;
    }

    private static float RecordOne(string path)
    {
        var format = new WaveFormat(SamplesPerSecond, 16, 1);
        using var capture = new WasapiRecorderBuilder().WithSharedMode().WithFormat(format).Build();
        using var file = new WaveFileWriter(path, format);
        using var stopped = new ManualResetEventSlim();
        var loudest = 0;
        capture.DataAvailable += (data, _, _, _) =>
        {
            file.Write(data);
            foreach (var sample in System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(data))
            {
                loudest = Math.Max(loudest, Math.Abs((int)sample));
            }
        };
        capture.RecordingStopped += (_, _) => stopped.Set();
        capture.StartRecording();
        for (var left = RecordSeconds; left > 0; left--)
        {
            Console.Write($"\rRecording... {left} ");
            Thread.Sleep(1000);
        }

        capture.StopRecording();
        stopped.Wait(2000);
        Console.WriteLine("\rDone.          ");
        return loudest / 32768f;
    }
}
