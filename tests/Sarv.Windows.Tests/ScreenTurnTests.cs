using System.Diagnostics;
using Sarv.Proof;

namespace Sarv.Windows.Tests;

public sealed class ScreenTurnTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly string _folder = Directory.CreateTempSubdirectory("sarv-turn").FullName;

    private string File => Path.Combine(_folder, "turn");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Only_one_holder_at_a_time()
    {
        var first = ScreenTurn.Take("first", File, Patience);
        var second = Task.Run(() => ScreenTurn.Take("second", File, Patience));
        await Task.Delay(600, TestContext.Current.CancellationToken);
        Assert.False(second.IsCompleted);

        // From another thread, as after an await.
        await Task.Run(first.Dispose, TestContext.Current.CancellationToken);
        (await second).Dispose();
    }

    [Fact]
    public void Waiting_ends_with_the_name_of_the_holder()
    {
        using var first = ScreenTurn.Take("the drawing session", File, Patience);
        var e = Assert.Throws<TimeoutException>(() => ScreenTurn.Take("second", File, TimeSpan.FromSeconds(0.3)));
        Assert.Contains("the drawing session", e.Message);
    }

    [Fact]
    public void A_killed_holder_frees_it()
    {
        using var holder = Process.Start(new ProcessStartInfo("powershell.exe",
            ["-NoProfile", "-Command", $"$f = [IO.File]::Open('{File}', 'OpenOrCreate', 'ReadWrite', 'Read'); 'ready'; Start-Sleep 60"])
        {
            RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        })!;
        try
        {
            Assert.Equal("ready", holder.StandardOutput.ReadLine());
            Assert.Throws<TimeoutException>(() => ScreenTurn.Take("too early", File, TimeSpan.FromSeconds(0.3)));
        }
        finally
        {
            holder.Kill();
            holder.WaitForExit();
        }

        ScreenTurn.Take("next", File, Patience).Dispose();
    }
}
