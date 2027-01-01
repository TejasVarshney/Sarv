namespace Sarv.Shell.Logic;

/// <summary>When to do work that would slow down something the student waits for.</summary>
internal static class QuietMoment
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>Ends after some seconds, at a moment in which nothing goes on.</summary>
    public static async Task ComesAsync(Func<bool> isBusy, TimeProvider time)
    {
        do
        {
            await Task.Delay(Wait, time);
        }
        while (isBusy());
    }
}
