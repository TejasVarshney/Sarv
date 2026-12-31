using System.Diagnostics;
using Sarv.Windows.Sound;

namespace Sarv.Proof;

/// <summary>Times the microphone and the voices. No sound is kept or judged.</summary>
internal static class SoundProof
{
    private const int Openings = 10;

    public static async Task<int> Microphone()
    {
        var report = new Report();
        var microphone = new Microphone();
        Report.Info("microphones", $"{microphone.List().Count} connected");

        // Windows keeps a microphone ready for a moment after use, which would make the next opening look quick.
        await Measure(report, microphone, "alone", prepared: false);
        await Measure(report, microphone, "prepared", prepared: true);
        return report.ExitCode;
    }

    /// <param name="prepared">As when the key went down 200 ms earlier.</param>
    private static async Task Measure(Report report, Microphone microphone, string how, bool prepared)
    {
        var (firsts, stops) = (new List<double>(), new List<double>());
        for (var i = 0; i < Openings; i++)
        {
            await Task.Delay(prepared ? 2300 : 400);
            if (prepared)
            {
                microphone.Prepare(null);
                await Task.Delay(200);
            }

            var clock = Stopwatch.StartNew();
            var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var recording = await microphone.StartAsync(null, default);
            var opened = clock.Elapsed.TotalMilliseconds;
            recording.Level += _ => first.TrySetResult();
            await first.Task.WaitAsync(TimeSpan.FromSeconds(3));
            firsts.Add(clock.Elapsed.TotalMilliseconds);

            await Task.Delay(300);
            var length = clock.Elapsed.TotalMilliseconds - opened;
            clock.Restart();
            var samples = (await recording.StopAsync()).Length;
            stops.Add(clock.Elapsed.TotalMilliseconds);
            Report.Info($"{how} {i + 1}", $"open after {opened:F0} ms, first sound after {firsts[^1]:F0}, off after {stops[^1]:F0}; {samples / 16.0:F0} ms heard in {length:F0}");
        }

        firsts.Sort();
        stops.Sort();
        report.Check($"first, {how}", firsts[Openings / 2] <= 150, $"median {firsts[Openings / 2]:F0} ms, longest {firsts[^1]:F0}; turning off median {stops[Openings / 2]:F0}, longest {stops[^1]:F0}");
    }
}
