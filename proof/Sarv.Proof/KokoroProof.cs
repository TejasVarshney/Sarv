using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Wave;
using Sarv.Windows;
using Sarv.Windows.Sound;

namespace Sarv.Proof;

/// <summary>
/// Has Kokoro read sentences, and our own speech recognizer write down what it hears. Nothing is played. The sentences are
/// written as WAV files into .tools/scratch, for a person to listen to.
/// </summary>
internal static class KokoroProof
{
    private static readonly (string Voice, string Text, string? Sounds)[] Sentences =
    [
        ("af_heart", "This is the nucleus.", null),
        ("af_heart", "The membrane decides what may come in, and what has to stay out.", null),
        ("bf_emma", "The loss falls by 25% after 3 epochs.", "The loss falls by 25% after three epochs."),
        ("am_michael", "The eigenvalues of a Hermitian matrix are real.", null),
        ("af_heart", "Water boils at 100 °C, and the area is x².", "Water boils at 100 degrees Celsius, and the area is x squared."),
        ("bm_george", "Force equals mass times acceleration, so F = m × a.", "Force equals mass times acceleration, so F equals m times a."),
        ("hf_alpha", "यह कोशिका का केंद्रक है।", null),
        ("hf_alpha", "पौधे सूरज की रोशनी से अपना भोजन बनाते हैं।", null),
        ("hf_beta", "पानी जड़ों से अंदर आता है और पत्तियों तक पहुँचता है।", null),
        ("hm_omega", "इस neural network में 3 layers हैं।", "इस neural network में तीन layers हैं।"),
        ("hm_psi", "पृथ्वी सूर्य के चारों ओर घूमती है।", null),
        ("hf_alpha", "पानी 100 °C पर उबलता है।", "पानी 100 डिग्री सेल्सियस पर उबलता है।"),
        ("hf_alpha", "अब बताओ, gravity क्या करती है?", "अब बताओ, ग्रैविटी क्या करती है?"),
    ];

    public static string? Folder() =>
        Environment.GetEnvironmentVariable("SARV_MODELS") is { } models && Path.Combine(models, "kokoro-v1.0") is var folder && Directory.Exists(folder) ? folder : null;

    public static async Task<int> Run()
    {
        var report = new Report();
        var folder = Folder() ?? throw new InvalidOperationException("Run tools/models.ps1 first.");
        using var kokoro = new KokoroVoices(() => folder, TimeProvider.System);
        await using var ears = new WhisperRecognizer(Path.Combine(folder, "..", "ggml-large-v3-turbo-q5_0.bin"));
        var output = Directory.CreateDirectory(Path.Combine(folder, "..", "..", "scratch", "kokoro")).FullName;
        await ears.WarmUpAsync(default);

        var clock = Stopwatch.StartNew();
        await kokoro.WarmUpAsync();
        report.Check("ready", clock.ElapsedMilliseconds < 3000, $"{kokoro.Voices.Count} voices after {clock.ElapsedMilliseconds} ms, {Environment.WorkingSet >> 20} MB with the speech model");

        var (took, lasts, right) = (new List<double>(), 0.0, 0);
        foreach (var (i, (voice, text, sounds)) in Sentences.Index())
        {
            clock.Restart();
            var made = await kokoro.SpeakAsync(text, voice, 1, default);
            took.Add(clock.Elapsed.TotalMilliseconds);
            lasts += made.Length / 2.0 / KokoroVoices.SamplesPerSecond;
            using (var file = new WaveFileWriter(Path.Combine(output, $"{i + 1:00}-{voice}.wav"), new WaveFormat(KokoroVoices.SamplesPerSecond, 16, 1)))
            {
                file.Write(made);
            }

            var heard = await ears.TranscribeAsync(ForRecognizer(made), default);
            var same = Likeness(sounds ?? text, heard);
            right += same >= 0.8 ? 1 : 0;
            Report.Info($"{voice} {took[^1]:F0} ms", $"{same:P0}  {text}  ->  {heard}");
        }

        report.Check("understood", right >= Sentences.Length * 0.8, $"{right} of {Sentences.Length} at least 80% alike");
        report.Check("quick", took.Average() < 700, $"a sentence takes {took.Average():F0} ms on average, {took.Max():F0} at most; made {lasts * 1000 / took.Sum():F1} times as fast as spoken");
        Report.Info("files", output);
        return report.ExitCode;
    }

    /// <summary>From 24,000 samples a second to 16,000: two for three.</summary>
    internal static float[] ForRecognizer(byte[] made)
    {
        var from = MemoryMarshal.Cast<byte, short>(made);
        var to = new float[from.Length * 2 / 3];
        for (var i = 0; i < to.Length; i++)
        {
            var at = i * 3 / 2;
            to[i] = (i % 2 == 0 ? from[at] : (from[at] + from[Math.Min(at + 1, from.Length - 1)]) / 2f) / 32768f;
        }

        return to;
    }

    /// <summary>1 when the letters are the same, by the number of letters to change.</summary>
    private static double Likeness(string said, string heard)
    {
        var (a, b) = (Letters(said), Letters(heard));
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var corner = row[0]++;
            for (var j = 1; j <= b.Length; j++)
            {
                (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
            }
        }

        return 1 - (row[^1] / (double)Math.Max(1, Math.Max(a.Length, b.Length)));

        static string Letters(string text) => string.Concat(text.Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark));
    }
}
