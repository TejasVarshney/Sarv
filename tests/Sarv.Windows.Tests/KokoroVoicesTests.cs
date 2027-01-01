using System.Runtime.InteropServices;
using Sarv.Fakes;
using Sarv.Windows.Sound;

namespace Sarv.Windows.Tests;

/// <summary>With a stand-in for the model. The real one is tried by the proof app's "speak --kokoro".</summary>
public class KokoroVoicesTests
{
    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public void It_offers_the_voices_whose_files_are_there()
    {
        using var folder = new Folder("af_heart", "hf_alpha");
        Assert.Equal(["af_heart", "hf_alpha"], KokoroVoices.In(folder.Path).Select(v => v.Id));
        File.Delete(Path.Combine(folder.Path, KokoroVoices.ModelFile));
        Assert.Empty(KokoroVoices.In(folder.Path));
        using var none = new KokoroVoices(() => null, TimeProvider.System, _ => throw new InvalidOperationException());
        Assert.Empty(none.Voices);
    }

    [Fact]
    public void The_silence_around_a_sentence_goes_and_nothing_is_cut_off()
    {
        var made = new float[24_000];
        made.AsSpan(8_000, 8_000).Fill(1.4f);
        var tidy = MemoryMarshal.Cast<byte, short>(KokoroVoices.Tidy(made)).ToArray();
        Assert.Equal(720 + 8_000 + 3_600, tidy.Length);
        Assert.All(tidy[..720], s => Assert.Equal(0, s));
        Assert.All(tidy[720..8_720], s => Assert.InRange(s, 32_000, 32_200));
        Assert.Empty(KokoroVoices.Tidy(new float[1000]));
    }

    [Theory]
    [InlineData("It is long, but it can be cut here.", "It is long,")]
    [InlineData("one two three four", "one two")]
    public void A_text_is_cut_where_one_would_breathe(string text, string first)
    {
        var halves = KokoroVoices.Halves(text)!.Value;
        Assert.Equal(first, halves.First);
        Assert.Equal(text, halves.First + halves.Second);
    }

    [Fact]
    public void One_word_cannot_be_cut() => Assert.Null(KokoroVoices.Halves("Donaudampfschifffahrt"));

    [Fact]
    public async Task A_sentence_that_is_too_long_is_made_in_parts()
    {
        using var folder = new Folder("af_heart");
        var model = new Model();
        using var voices = new KokoroVoices(() => folder.Path, TimeProvider.System, _ => model);
        var text = string.Join(' ', Enumerable.Repeat("word", 200));
        await voices.SpeakAsync(text, "af_heart", 1, Stop);
        Assert.Equal(4, model.Said.Count);
        Assert.Equal(text, string.Concat(model.Said.Select(s => s["af_heart: ".Length..])));
    }

    [Fact]
    public async Task The_model_is_let_go_of_after_ten_quiet_minutes_and_comes_back()
    {
        using var folder = new Folder("af_heart", "hf_alpha");
        var time = new ManualTime();
        var loaded = new List<Model>();
        using var voices = new KokoroVoices(() => folder.Path, time, _ =>
        {
            loaded.Add(new());
            return loaded[^1];
        });
        await voices.WarmUpAsync();
        Assert.Equal(["af_heart", "hf_alpha"], loaded[0].Said.Select(s => s[..s.IndexOf(':', StringComparison.Ordinal)]));
        await voices.WarmUpAsync();
        Assert.Equal(2, loaded[0].Said.Count);
        time.Advance(TimeSpan.FromMinutes(9));
        await voices.SpeakAsync("One.", "af_heart", 1, Stop);
        time.Advance(TimeSpan.FromMinutes(9));
        Assert.False(loaded[0].IsGone);
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(SpinWait.SpinUntil(() => loaded[0].IsGone, 2000));
        await voices.SpeakAsync("Two.", "af_heart", 1, Stop);
        Assert.Equal(2, loaded.Count);
    }

    /// <summary>It would have to wait for the other language otherwise, which it may not even need.</summary>
    [Fact]
    public async Task Getting_ready_gives_way_to_a_sentence_and_goes_on_after_it()
    {
        using var folder = new Folder("af_heart", "hf_alpha");
        using var goOn = new ManualResetEventSlim();
        var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var model = new Model
        {
            Before = () =>
            {
                begun.TrySetResult();
                goOn.Wait(5000);
            },
        };
        using var voices = new KokoroVoices(() => folder.Path, TimeProvider.System, _ => model);
        var ready = voices.WarmUpAsync();
        await begun.Task.WaitAsync(Stop);
        var sentence = voices.SpeakAsync("One.", "af_heart", 1, Stop);
        goOn.Set();
        await sentence;
        await ready;
        Assert.Equal(["af_heart: This is the first one.", "af_heart: One.", "hf_alpha: यह पहला है।"], model.Said);
    }

    /// <summary>With empty files.</summary>
    internal sealed class Folder : IDisposable
    {
        public Folder(params string[] voices)
        {
            Directory.CreateDirectory(Path);
            foreach (var file in voices.Select(v => v + ".bin").Append(KokoroVoices.ModelFile).Append(KokoroVoices.SignsFile))
            {
                File.WriteAllText(System.IO.Path.Combine(Path, file), "");
            }
        }

        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Sarv.Windows.Tests", Guid.NewGuid().ToString("N"));

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    internal sealed class Model : IVoiceModel
    {
        public List<string> Said { get; } = [];

        public bool IsBroken { get; set; }

        /// <summary>Called while it makes a sentence.</summary>
        public Action? Before { get; init; }

        public bool IsGone { get; private set; }

        public int CountSounds(string text, string voice) => text.Length;

        public float[] Speak(string text, string voice, float speed, CancellationToken ct)
        {
            if (IsBroken)
            {
                throw new InvalidOperationException("The model is broken.");
            }

            Before?.Invoke();
            Said.Add($"{voice}: {text}");
            return [.. Enumerable.Repeat(0.5f, KokoroVoices.SamplesPerSecond)];
        }

        public void Dispose() => IsGone = true;
    }
}
