using System.Runtime.InteropServices;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace Sarv.Windows.Tests;

/// <summary>Uses a real speech model and one of Windows' own voices. Skipped where tools\models.ps1 has not been run.</summary>
public class WhisperRecognizerTests
{
    [Fact]
    public async Task Speech_becomes_text()
    {
        var model = Path.Combine(Environment.GetEnvironmentVariable("SARV_MODELS") ?? "", "ggml-small-q5_1.bin");
        Assert.SkipUnless(File.Exists(model), "The speech model is not on this PC.");
        var stop = TestContext.Current.CancellationToken;
        await using var recognizer = new WhisperRecognizer(model);
        await recognizer.WarmUpAsync(stop);
        Assert.Contains("nucleus", await recognizer.TranscribeAsync(await Speak("Where is the nucleus of this cell?"), stop), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("", await recognizer.TranscribeAsync(new float[16000 * 2], stop));
    }

    /// <summary>The small model took one of the owner's Hindi questions for Urdu. The recordings are only on their PC.</summary>
    [Fact]
    public async Task Speech_is_only_ever_read_as_English_or_Hindi()
    {
        var models = Environment.GetEnvironmentVariable("SARV_MODELS") ?? "";
        var model = Path.Combine(models, "ggml-small-q5_1.bin");
        var recordings = Path.Combine(models, "..", "recordings");
        Assert.SkipUnless(File.Exists(model) && Directory.Exists(recordings), "The speech model or the recordings are not on this PC.");
        await using var recognizer = new WhisperRecognizer(model);
        foreach (var hindi in Directory.GetFiles(recordings, "*hindi.wav"))
        {
            var samples = MemoryMarshal.Cast<byte, short>((await File.ReadAllBytesAsync(hindi, TestContext.Current.CancellationToken)).AsSpan(44)).ToArray();
            var text = await recognizer.TranscribeAsync(samples.Select(s => s / 32768f).ToArray(), TestContext.Current.CancellationToken);
            Assert.Contains(text, c => c is >= '\u0900' and <= '\u097F');
            Assert.DoesNotContain(text, c => c is >= '\u0600' and <= '\u06FF');

            // Reading it again as Hindi must not make the next sentence Hindi.
            Assert.Contains("nucleus", await recognizer.TranscribeAsync(
                await Speak("Where is the nucleus of this cell?"), TestContext.Current.CancellationToken), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(" What does the nucleus do? ", "What does the nucleus do?")]
    [InlineData(" कोशिका भित्ति क्या है?", "कोशिका भित्ति क्या है?")]
    [InlineData("[BLANK_AUDIO]", "")]
    [InlineData("(music) What is this?", "What is this?")]
    [InlineData("What is this? [Background noise]", "What is this?")]
    [InlineData("(speaking in foreign language)", "")]
    [InlineData("(हँसी की आवाज़)", "")]
    [InlineData("What is the derivative of f(x)?", "What is the derivative of f(x)?")]
    [InlineData("Solve (x+1)(x-2) = 0.", "Solve (x+1)(x-2) = 0.")]
    [InlineData("Is 3 in [0, 5]?", "Is 3 in [0, 5]?")]
    [InlineData("(x+1)", "(x+1)")]
    [InlineData("What is ATP (adenosine triphosphate)?", "What is ATP (adenosine triphosphate)?")]
    [InlineData(" ༼ ༼ ༼ ༼ ༼ ༼", "")]
    [InlineData("________________", "")]
    public void Only_words_are_kept(string whisper, string kept) => Assert.Equal(kept, WhisperRecognizer.WordsIn(whisper));

    private static async Task<float[]> Speak(string text)
    {
        using var voice = new SpeechSynthesizer();
        voice.Voice = SpeechSynthesizer.AllVoices.First(v => v.Language.StartsWith("en", StringComparison.Ordinal));
        using var stream = await voice.SynthesizeTextToStreamAsync(text);
        var bytes = new byte[stream.Size];
        using var reader = new DataReader(stream);
        await reader.LoadAsync((uint)stream.Size);
        reader.ReadBytes(bytes);

        // A plain WAV file: 16-bit samples after a 44-byte header, at 16,000 or another whole multiple of 8,000 a second.
        var rate = BitConverter.ToInt32(bytes, 24);
        var samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan(44)).ToArray();
        return Enumerable.Range(0, (int)(samples.Length * 16000L / rate) - 1)
            .Select(i => samples[(int)(i * (long)rate / 16000)] / 32768f).ToArray();
    }
}
