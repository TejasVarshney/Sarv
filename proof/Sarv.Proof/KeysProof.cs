using Sarv.Windows.Keys;

namespace Sarv.Proof;

/// <summary>Shows what the talk key does, and how long it makes Windows wait at each key.</summary>
internal static class KeysProof
{
    public static int Run(TimeSpan length)
    {
        using var key = new TalkKey { WatchEscape = true };
        key.Happened += e => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  {e}");
        key.EscapePressed += () => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  Esc");
        Console.WriteLine($"Hold Ctrl+Alt. This goes on for {length.TotalSeconds:F0} s. No other key is shown or kept.");
        Thread.Sleep(length);

        var delays = key.Delays.Order().ToList();
        if (delays.Count == 0)
        {
            Report.Info("keyboard delay", "no key was pressed");
            return 0;
        }

        var report = new Report();
        var most = delays[(int)((delays.Count - 1) * 0.99)];
        report.Check("keyboard delay", most < TimeSpan.FromMilliseconds(1),
            $"{delays.Count} key changes: 99% within {most.TotalMicroseconds:F1} µs, longest {delays[^1].TotalMicroseconds:F1}");
        return report.ExitCode;
    }
}
