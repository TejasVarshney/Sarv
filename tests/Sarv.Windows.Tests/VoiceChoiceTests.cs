using Sarv.Core.Speaking;
using Sarv.Windows.Sound;

namespace Sarv.Windows.Tests;

public class VoiceChoiceTests
{
    private const string Mixed = "H₂O में दो hydrogen होते हैं.";

    private static readonly VoiceInfo Zira = new("zira", "Zira", "en-US");
    private static readonly VoiceInfo Heera = new("heera", "Heera", "en-IN");
    private static readonly VoiceInfo Ravi = new("ravi", "Ravi", "en-IN");
    private static readonly VoiceInfo Kalpana = new("kalpana", "Kalpana", "hi-IN");
    private static readonly VoiceInfo Hemant = new("hemant", "Hemant", "hi-IN");
    private static readonly VoiceInfo Hans = new("hans", "Hans", "de-DE");
    private static readonly SpeakingOptions AnyVoice = new(null, null, 1);

    [Fact]
    public void An_Indian_English_voice_reads_English() =>
        Assert.Equal(Heera, VoiceChoice.For("The nucleus.", [Hans, Zira, Heera, Ravi, Kalpana], AnyVoice));

    [Fact]
    public void Any_English_voice_will_do_without_an_Indian_one() =>
        Assert.Equal(Zira, VoiceChoice.For("The nucleus.", [Hans, Kalpana, Zira], AnyVoice));

    [Fact]
    public void A_Hindi_voice_reads_Hindi() => Assert.Equal(Kalpana, VoiceChoice.For("यह केंद्रक है।", [Heera, Kalpana, Hemant], AnyVoice));

    [Fact]
    public void One_Hindi_word_makes_the_whole_sentence_Hindi() =>
        Assert.Equal(Kalpana, VoiceChoice.For(Mixed, [Heera, Kalpana], AnyVoice));

    [Fact]
    public void The_chosen_voices_come_first()
    {
        VoiceInfo[] all = [Zira, Heera, Ravi, Kalpana, Hemant];
        var chosen = new SpeakingOptions("zira", "hemant", 1);
        Assert.Equal(Zira, VoiceChoice.For("The nucleus.", all, chosen));
        Assert.Equal(Hemant, VoiceChoice.For(Mixed, all, chosen));
    }

    [Fact]
    public void A_Kokoro_voice_comes_before_those_of_Windows()
    {
        VoiceInfo[] all = [Heera, Kalpana, new("af_heart", "Heart", "en-US"), new("hf_alpha", "Alpha", "hi-IN")];
        Assert.Equal("af_heart", VoiceChoice.For("The nucleus.", all, AnyVoice)!.Id);
        Assert.Equal("hf_alpha", VoiceChoice.For(Mixed, all, AnyVoice)!.Id);
        Assert.Equal(Heera, VoiceChoice.For("The nucleus.", all, new("heera", null, 1)));
    }

    [Theory]
    [InlineData("gone")]
    [InlineData("kalpana")]
    public void A_chosen_voice_that_was_removed_or_speaks_another_language_gives_way(string chosen) =>
        Assert.Equal(Heera, VoiceChoice.For("The nucleus.", [Heera, Kalpana], new(chosen, null, 1)));

    [Fact]
    public void Nothing_reads_Hindi_without_a_Hindi_voice() => Assert.Null(VoiceChoice.For(Mixed, [Zira, Heera, Ravi], AnyVoice));

    /// <summary>The Hindi full stop and digits alone are no Hindi words.</summary>
    [Fact]
    public void A_Hindi_full_stop_does_not_make_a_sentence_Hindi() =>
        Assert.Equal(Heera, VoiceChoice.For("The nucleus।", [Heera, Kalpana], AnyVoice));
}
