using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using MisakiSharp;

namespace Sarv.Windows.Sound;

/// <summary>
/// The Kokoro voice model. It runs on the processor: the graphics card would have to be set up anew for every length of
/// sentence, which takes seconds.
/// </summary>
internal sealed class KokoroModel : IVoiceModel
{
    private const int Style = 256;

    /// <summary>More does not make it faster, and leaves less for the student's own programs.</summary>
    private static readonly int Threads = Math.Clamp(Environment.ProcessorCount / 3, 1, 8);

    private readonly Dictionary<char, long> _signs;
    private readonly Dictionary<string, float[]> _voices;
    private readonly InferenceSession _session;
    private readonly Lazy<EnglishG2P> _american = new(() => new());
    private readonly Lazy<EnglishG2P> _british = new(() => new(british: true));
    private readonly Lazy<EspeakG2P> _hindi = new(() => new("hi"));

    /// <param name="folder">With the model, its list of signs and one file for each voice.</param>
    public KokoroModel(string folder)
    {
        using (var list = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, KokoroVoices.SignsFile))))
        {
            _signs = list.RootElement.GetProperty("model").GetProperty("vocab").EnumerateObject()
                .Where(p => p.Name.Length == 1).ToDictionary(p => p.Name[0], p => p.Value.GetInt64());
        }

        _voices = KokoroVoices.In(folder).ToDictionary(
            v => v.Id, v => MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(KokoroVoices.FileOf(folder, v.Id))).ToArray());
        using var options = new SessionOptions { IntraOpNumThreads = Threads };

        // Otherwise its threads keep the processor busy between sentences, waiting for the next one.
        options.AddSessionConfigEntry("session.force_spinning_stop", "1");
        _session = new(Path.Combine(folder, KokoroVoices.ModelFile), options);
    }

    public int CountSounds(string text, string voice) => Signs(text, voice).Length;

    public float[] Speak(string text, string voice, float speed, CancellationToken ct)
    {
        var signs = Signs(text, voice);
        if (signs.Length == 0)
        {
            return [];
        }

        var all = _voices[voice];
        var row = Math.Min(signs.Length, (all.Length / Style) - 1);
        using var sounds = OrtValue.CreateTensorValueFromMemory([0L, .. signs, 0L], [1, signs.Length + 2]);
        using var style = OrtValue.CreateTensorValueFromMemory(all.AsSpan(row * Style, Style).ToArray(), [1, Style]);
        using var pace = OrtValue.CreateTensorValueFromMemory([speed], [1]);
        using var run = new RunOptions();
        using var stop = ct.Register(() => run.Terminate = true);
        try
        {
            using var made = _session.Run(run, ["input_ids", "style", "speed"], [sounds, style, pace], _session.OutputNames);
            return made[0].GetTensorDataAsSpan<float>().ToArray();
        }
        catch (OnnxRuntimeException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
    }

    public void Dispose() => _session.Dispose();

    /// <summary>Signs that the model does not know are left out.</summary>
    private long[] Signs(string text, string voice)
    {
        var sounds = voice[0] switch
        {
            'h' => _hindi.Value.Phonemize(text),
            'b' => _british.Value.Phonemize(text).Item1,
            _ => _american.Value.Phonemize(text).Item1,
        };
        return [.. sounds.Where(_signs.ContainsKey).Select(c => _signs[c])];
    }
}
