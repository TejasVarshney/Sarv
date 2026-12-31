using System.Diagnostics;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using Sarv.Core.Speaking;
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

        await CheckNotInUse(report, microphone);

        // Windows keeps a microphone ready for a moment after use, which would make the next opening look quick.
        await Measure(report, microphone, "alone", prepared: false);
        await Measure(report, microphone, "prepared", prepared: true);
        return report.ExitCode;
    }

    /// <summary>Only the first sentence is heard. The others are stopped as soon as they begin.</summary>
    public static async Task<int> Speak()
    {
        string[] sentences =
        [
            "This is the nucleus.",
            "It holds the instructions for every part of the cell.",
            "Water, or H₂O, moves in through the roots.",
            "The area is x², so doubling the side gives four times as much.",
            "Look at the green parts: they are chloroplasts, and they turn light into sugar.",
            "6CO₂ + 6H₂O → C₆H₁₂O₆ + 6O₂.",
            "At 100 °C water boils.",
            "The cell wall gives the plant its shape, while the membrane decides what may come in and what has to stay out.",
            "Why do you think the vacuole is so big?",
            "Try the next one yourself.",
        ];
        var report = new Report();
        using var speaker = new Speaker(KokoroProof.Folder);
        var options = new SpeakingOptions(null, null, 1);
        Report.Info("voices", string.Join(", ", speaker.Voices.Select(v => $"{v.Name} ({v.Language})")));
        Report.Info("Hindi", speaker.CanSpeak("यह केंद्रक है।") ? "can be spoken" : "cannot be spoken: no Hindi voice is installed");

        var ready = new List<ISpokenSentence>();
        var times = new List<double>();
        foreach (var sentence in sentences)
        {
            var clock = Stopwatch.StartNew();
            ready.Add(await speaker.PrepareAsync(sentence, options, default));
            times.Add(clock.Elapsed.TotalMilliseconds);
            Report.Info($"sentence {ready.Count}", $"ready after {times[^1]:F0} ms, lasts {ready[^1].Length.TotalSeconds:F1} s");
        }

        report.Check("preparing", times.Max() <= 200, $"longest {times.Max():F0} ms, median {times.Order().ElementAt(times.Count / 2):F0}");

        var playing = Stopwatch.StartNew();
        double begun = 0;
        await ready[0].PlayAsync(() => begun = playing.Elapsed.TotalMilliseconds, default);
        var (whole, length) = (playing.Elapsed.TotalMilliseconds, ready[0].Length.TotalMilliseconds);
        report.Check("playing", Math.Abs(whole - begun - length) < 300, $"begins after {begun:F0} ms, ends {whole - begun:F0} ms later; the sentence lasts {length:F0}");

        var stops = new List<double>();
        var begins = new List<double>();
        foreach (var sentence in ready.Skip(1))
        {
            using var quiet = new CancellationTokenSource();
            var heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var clock = Stopwatch.StartNew();
            var saying = sentence.PlayAsync(() => heard.TrySetResult(), quiet.Token);
            await Task.WhenAny(heard.Task, saying).WaitAsync(TimeSpan.FromSeconds(10));
            begins.Add(clock.Elapsed.TotalMilliseconds);
            clock.Restart();
            quiet.Cancel();
            stops.Add(clock.Elapsed.TotalMilliseconds);
            try
            {
                await saying;
                report.Check("cancelling", false, "a sentence went on");
            }
            catch (OperationCanceledException)
            {
            }
        }

        Report.Info("beginning", $"longest {begins.Max():F0} ms, median {begins.Order().ElementAt(begins.Count / 2):F0}");
        report.Check("stopping", stops.Max() <= 50, $"the device was stopped within {stops.Max():F0} ms at the longest, in {stops.Count} sentences");
        ready.ForEach(r => r.Dispose());
        return report.ExitCode;
    }

    /// <summary>
    /// Getting ready happens at every Ctrl+Alt, so Windows must not show the microphone as in use then. The state of the
    /// sound session tells; a real recording must change it, or it would prove nothing. What Windows wrote down for its
    /// privacy page is shown as well, but on the PC this was made on, it does not write down our real recordings either.
    /// </summary>
    private static async Task CheckNotInUse(Report report, Microphone microphone)
    {
        var before = LastUse();
        microphone.Prepare(null);
        var sessions = new HashSet<string>();
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(40);
            sessions.UnionWith(OurSessions());
        }

        await Task.Delay(1000);
        report.Check("not in use", LastUse() == before && !sessions.Contains("AudioSessionStateActive"),
            $"after getting ready alone, Windows' record of microphone use is {(LastUse() == before ? "unchanged" : "newer")}; our sound session was {Names(sessions)}");

        await using (var recording = await microphone.StartAsync(null, default))
        {
            await Task.Delay(300);
            sessions = OurSessions();
        }

        await Task.Delay(300);
        report.Check("in use", sessions.Contains("AudioSessionStateActive"),
            $"after a real recording that is {(LastUse() == before ? "unchanged" : "newer")}; our sound session was {Names(sessions)}");

        static string Names(HashSet<string> states) => states.Count == 0 ? "not there" : string.Join(" and ", states);
    }

    /// <summary>
    /// What Windows wrote down about microphone use by any program; it is only read, and compared. It books a program under
    /// the app that started it, so ours has no fixed place.
    /// </summary>
    private static string LastUse()
    {
        const string records = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
        using var root = Registry.CurrentUser.OpenSubKey(records);
        using var plain = root?.OpenSubKey("NonPackaged");
        return string.Join('|', Times(root).Concat(Times(plain)));

        static IEnumerable<string> Times(RegistryKey? parent)
        {
            foreach (var name in parent?.GetSubKeyNames() ?? [])
            {
                using var key = parent!.OpenSubKey(name);
                yield return $"{name} {key?.GetValue("LastUsedTimeStart")} {key?.GetValue("LastUsedTimeStop")}";
            }
        }
    }

    private static HashSet<string> OurSessions()
    {
        using var devices = new MMDeviceEnumerator();
        var sessions = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console).AudioSessionManager.Sessions;
        var states = new HashSet<string>();
        for (var i = 0; i < sessions.Count; i++)
        {
            if (sessions[i].GetProcessID == Environment.ProcessId)
            {
                states.Add(sessions[i].State.ToString());
            }
        }

        return states;
    }

    /// <param name="prepared">As when the key went down 200 ms earlier.</param>
    private static async Task Measure(Report report, Microphone microphone, string how, bool prepared)
    {
        var (firsts, stops) = (new List<double>(), new List<double>());
        for (var i = 0; i < Openings; i++)
        {
            await Task.Delay(prepared ? 1300 : 400);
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
