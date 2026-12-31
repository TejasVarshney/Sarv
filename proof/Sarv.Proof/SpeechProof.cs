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

                // The time hardly depends on what is said, and the processor takes long enough to need few runs.
                foreach (var (name, samples) in onCard ? recordings : recordings.Take(model.Contains("small", StringComparison.Ordinal) ? 3 : 1))
                {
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

    /// <summary>
    /// Shows each question, records it, and asks the person whether either model heard it right. With
    /// <paramref name="again"/>, it only asks about the recordings that exist.
    /// </summary>
    public static async Task<int> Record(bool again)
    {
        Directory.CreateDirectory(Folder);
        Console.WriteLine("Getting the speech models ready...");
        await using var small = new WhisperRecognizer(ModelPath("ggml-small-q5_1.bin"));
        await using var large = new WhisperRecognizer(ModelPath("ggml-large-v3-turbo-q5_0.bin"));
        await small.WarmUpAsync(default);
        await large.WarmUpAsync(default);

        for (var i = 0; i < OurPicture.Questions.Length; i++)
        {
            var (name, sentence) = OurPicture.Questions[i];
            var path = Path.Combine(Folder, name + ".wav");
            while (true)
            {
                Console.WriteLine();
                Console.WriteLine($"--- Question {i + 1} of {OurPicture.Questions.Length} ---");
                Console.WriteLine();
                Console.WriteLine($"      {sentence}");
                Console.WriteLine();
                if (!again)
                {
                    Console.Write("Press Enter to start. ");
                    Console.ReadLine();
                    if (RecordOne(path) < 0.03)
                    {
                        Console.WriteLine("That was too quiet to hear. Let us do the same question once more, a little closer to the PC.");
                        continue;
                    }
                }

                var samples = Recordings().Single(r => r.Name == name).Samples;
                var (first, second) = (await small.TranscribeAsync(samples, default), await large.TranscribeAsync(samples, default));
                Console.WriteLine("The app heard:");
                Console.WriteLine($"   1.  {first}");
                Console.WriteLine($"   2.  {second}");
                Console.Write("Which one says what you said? Type 1, 2, both, none, or r to record it again: ");
                var answer = Console.ReadLine()?.Trim() ?? "";
                if (!again && answer.StartsWith('r'))
                {
                    continue;
                }

                File.AppendAllText(
                    Path.Combine(OurPicture.Tools, "owner-check.log"),
                    $"Q: {name}  {sentence}\n   1 small: {first}\n   2 large: {second}\nA: {answer}\n");
                break;
            }
        }

        return 0;
    }

    /// <summary>Records until the person presses Enter, and returns the loudest moment.</summary>
    private static float RecordOne(string path)
    {
        var format = new WaveFormat(SamplesPerSecond, 16, 1);
        using var capture = new WasapiRecorderBuilder().WithSharedMode().WithFormat(format).Build();
        using var file = new WaveFileWriter(path, format);
        using var listening = new ManualResetEventSlim();
        using var stopped = new ManualResetEventSlim();
        var loudest = 0;
        capture.DataAvailable += (data, _, _, _) =>
        {
            listening.Set();
            file.Write(data);
            foreach (var sample in MemoryMarshal.Cast<byte, short>(data))
            {
                loudest = Math.Max(loudest, Math.Abs((int)sample));
            }
        };
        capture.RecordingStopped += (_, _) => stopped.Set();
        capture.StartRecording();
        listening.Wait(3000);
        Console.Write(">>> SPEAK NOW. Press Enter when you have finished. ");
        Console.ReadLine();
        capture.StopRecording();
        stopped.Wait(2000);
        return loudest / 32768f;
    }
}
