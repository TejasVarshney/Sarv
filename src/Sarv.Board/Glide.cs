namespace Sarv.Board;

/// <summary>A movement that starts quickly and ends slowly. By default, one that is over.</summary>
internal readonly record struct Glide(TimeSpan Start, TimeSpan Length)
{
    public bool IsRunning(TimeSpan now) => now < Start + Length;

    /// <summary>How far it is, from 0 to 1.</summary>
    public double Share(TimeSpan now)
    {
        if (!IsRunning(now))
        {
            return 1;
        }

        var left = 1 - Math.Clamp((now - Start) / Length, 0, 1);
        return 1 - (left * left * left);
    }

    public double Between(double from, double to, TimeSpan now) => Share(now) is var share && share >= 1 ? to : from + ((to - from) * share);
}
