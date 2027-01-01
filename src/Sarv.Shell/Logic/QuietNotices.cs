namespace Sarv.Shell.Logic;

/// <summary>
/// For messages that come mostly in the middle of a lesson. The island has no room for one then, and would drop it.
/// </summary>
/// <param name="isBusy">Whether the island has something else to show.</param>
internal sealed class QuietNotices(Func<bool> isBusy, Action<IslandNotice> say, TimeProvider time)
{
    /// <summary>Says it at once, or as soon as nothing else goes on. Ends when it is said.</summary>
    public async Task SayAsync(IslandNotice notice)
    {
        if (isBusy())
        {
            await QuietMoment.ComesAsync(isBusy, time);
        }

        say(notice);
    }
}
