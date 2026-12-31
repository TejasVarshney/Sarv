using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Sarv.Windows;
using Whisper.net.LibraryLoader;
using Whisper.net.Logger;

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

    /// <summary>Every recording, read by both models, on the graphics card and on the processor.</summary>
    public static async Task<int> Compare()
    {
        var recordings = Recordings();
        if (recordings.Count == 0)
        {
            Console.WriteLine("There are no recordings yet. Run speech --record first.");
            return 2;
        }

        LogProvider.AddLogger((_, line) =>
        {
            if (line?.Contains("ggml_vulkan: 0", StringComparison.Ordinal) == true || line?.Contains("using device", StringComparison.Ordinal) == true)
            {
                Report.Info("engine", line.Trim());
            }
        });
        foreach (var model in new[] { "ggml-small-q5_1.bin", "ggml-large-v3-turbo-q5_0.bin" })
        {
            foreach (var onCard in new[] { true, false })
            {
                Console.WriteLine();
                Console.WriteLine($"== {model} on the {(onCard ? "graphics card" : "processor")}");
                await using var recognizer = new WhisperRecognizer(ModelPath(model), onCard);
                var clock = Stopwatch.StartNew();
                await recognizer.WarmUpAsync(default);
                Report.Info("load + warm up", $"{clock.ElapsedMilliseconds} ms with {RuntimeOptions.LoadedLibrary}");
                foreach (var (name, samples) in recordings)
                {
                    // The processor is slow enough that one run tells enough.
                    var times = new List<double>();
                    var text = "";
                    for (var run = 0; run < (onCard ? 3 : 1); run++)
                    {
                        clock.Restart();
                        text = await recognizer.TranscribeAsync(samples, default);
                        times.Add(clock.Elapsed.TotalMilliseconds);
                    }

                    Report.Info(name, $"{times.Max(),5:F0} ms  {text}");
                }
            }
        }

        return 0;
    }

    public static string ModelPath(string model) => Path.Combine(Models, model);

    public static List<(string Name, float[] Samples)> Recordings() => !Directory.Exists(Folder) ? [] :
        [.. Directory.GetFiles(Folder, "*.wav").Order().Select(file =>
        {
            using var wave = new WaveFileReader(file);
            var bytes = new byte[wave.Length];
            wave.ReadExactly(bytes);
            return (Path.GetFileNameWithoutExtension(file), MemoryMarshal.Cast<byte, short>(bytes).ToArray().Select(s => s / 32768f).ToArray());
        })];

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
            foreach (var sample in MemoryMarshal.Cast<byte, short>(data))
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
