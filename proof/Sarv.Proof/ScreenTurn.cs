namespace Sarv.Proof;

/// <summary>
/// Lets one program at a time use the screen and the sound of this PC for checks, across all worktrees, because they
/// would spoil each other's results. The turn is a file that only its holder can write to; Windows gives it back
/// however the holder ends. Do not take it twice in one program at the same time: the second waits for the first.
/// </summary>
internal static class ScreenTurn
{
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(15);

    /// <summary>In .tools, which all worktrees share. tools/dev.ps1 finds it and sets SARV_MODELS.</summary>
    private static string Shared => Path.Combine(
        Path.GetDirectoryName(Environment.GetEnvironmentVariable("SARV_MODELS"))
            ?? throw new InvalidOperationException("Run . .\\tools\\dev.ps1 first: without SARV_MODELS, no other program knows about this turn."),
        "screen-turn");

    /// <param name="who">Shown to those who have to wait.</param>
    /// <exception cref="TimeoutException">Someone else had it for 15 minutes.</exception>
    public static IDisposable Take(string who) => Take(who, Shared, Longest);

    internal static IDisposable Take(string who, string path, TimeSpan patience)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var until = DateTime.UtcNow + patience;
        for (var told = false; ; told = true)
        {
            try
            {
                var turn = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
                turn.SetLength(0);
                turn.Write(System.Text.Encoding.UTF8.GetBytes($"{who}, since {DateTime.Now:HH:mm:ss}"));
                turn.Flush();
                return turn;
            }
            catch (IOException) when (DateTime.UtcNow < until)
            {
                if (!told)
                {
                    Console.WriteLine($"Waiting for the screen. It is used by {Holder(path)}.");
                }

                Thread.Sleep(250);
            }
            catch (IOException e)
            {
                throw new TimeoutException($"The screen is still used by {Holder(path)}.", e);
            }
        }
    }

    private static string Holder(string path)
    {
        try
        {
            using var file = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return file.ReadToEnd() is { Length: > 0 } name ? name : "someone";
        }
        catch (IOException)
        {
            return "someone";
        }
    }
}
