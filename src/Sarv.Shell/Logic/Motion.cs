using Sarv.Core.Geometry;

namespace Sarv.Shell.Logic;

/// <summary>Follows how loud the student is: up quickly, down slowly, as a voice looks natural. Hear it on any thread.</summary>
internal sealed class LevelMeter
{
    private static readonly TimeSpan Rise = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan Fall = TimeSpan.FromMilliseconds(160);
    private volatile float _heard;

    public double Level { get; private set; }

    public void Hear(float level) => _heard = float.IsNaN(level) ? 0 : Math.Clamp(level, 0, 1);

    /// <summary>The level to show after this much more time.</summary>
    public double Step(TimeSpan time)
    {
        double heard = _heard;
        return Level = heard + ((Level - heard) * Math.Exp(-(time / (heard > Level ? Rise : Fall))));
    }
}

/// <summary>
/// How a caption that is too long moves up while its sentence is spoken: evenly, with the spoken line in the middle of
/// what is in sight.
/// </summary>
/// <param name="Height">Of the whole text.</param>
/// <param name="InSight">How much of that can be seen at once.</param>
internal readonly record struct CaptionMove(double Height, double InSight, TimeSpan Length)
{
    public double Distance => Math.Max(0, Height - InSight);

    public TimeSpan Start => Length * (InSight / 2 / Height);

    public TimeSpan End => Length - Start;
}

internal static class FullScreen
{
    /// <summary>Whether a window has the whole monitor to itself, like a game or a video.</summary>
    /// <param name="hasTitle">A maximised window has one, and can reach past the edges of the monitor.</param>
    /// <param name="board">Where the blackboard is, if it is open. It lies over the window that is in front, or has the front itself.</param>
    public static bool Is(RectD window, bool hasTitle, RectD monitor, RectD? board) =>
        board != monitor && !hasTitle && window.X <= monitor.X && window.Y <= monitor.Y && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
}
