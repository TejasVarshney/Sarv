namespace Sarv.Windows.Sound;

/// <summary>Makes speech on this PC. Used by one caller at a time.</summary>
internal interface IVoiceModel : IDisposable
{
    /// <summary>One channel, <see cref="KokoroVoices.SamplesPerSecond"/>, from -1 to 1.</summary>
    /// <param name="text">Not too long, see <see cref="CountSounds"/>.</param>
    float[] Speak(string text, string voice, float speed, CancellationToken ct);

    /// <summary>How many signs the model gets for this text. It takes up to <see cref="KokoroVoices.MostSounds"/>.</summary>
    int CountSounds(string text, string voice);
}
