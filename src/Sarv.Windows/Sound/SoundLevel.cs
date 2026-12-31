namespace Sarv.Windows.Sound;

/// <summary>How loud it is, for the moving line in the island: 0 at -50 dB or less, 1 at the loudest a microphone can say.</summary>
internal sealed class SoundLevel(int samplesPerSecond, Action<float> say)
{
    private const double QuietestDb = -50;
    private const int TimesPerSecond = 30;

    private readonly int _samplesEach = samplesPerSecond / TimesPerSecond;
    private double _squares;
    private int _count;

    public void Hear(ReadOnlySpan<short> samples)
    {
        foreach (var sample in samples)
        {
            var value = sample / 32768.0;
            _squares += value * value;
            if (++_count == _samplesEach)
            {
                var db = 10 * Math.Log10(Math.Max(_squares / _count, 1e-12));
                (_squares, _count) = (0, 0);
                say((float)Math.Clamp(1 - (db / QuietestDb), 0, 1));
            }
        }
    }
}
