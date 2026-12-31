using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Sarv.Proof.Island;

/// <summary>
/// The whole island with a real teacher and stand-ins for the rest: every state comes when it should, full-screen apps
/// stay in full screen, the keyboard reaches everything, and doing nothing costs nothing.
/// </summary>
internal static class DemoProof
{
    /// <summary>What has to be on the island after each step: kind, state, problem, text. A star stands for anything.</summary>
    private static readonly (string Step, string Shown)[] Expected =
    [
        ("dot", "Dot|Idle||"),
        ("listening", "Listening|Listening||Listening"),
        ("thinking", "Thinking|Thinking||Thinking"),
        ("still-thinking", "Thinking|StillThinking||Still thinking"),
        ("first-sentence", "Caption|Answering||This is the nucleus."),
        ("second-sentence", "Caption|Answering||The nucleus holds the cell's DNA*"),
        ("hindi-sentence", "Caption|Answering||केंद्रक*"),
        ("drawings", "Drawings|Idle||"),
        ("drawings-hidden", "Drawings|Idle||"),
        ("open", "Open|Idle||"),
        ("without-captions", "Speaking|Answering||"),
        ("nothing-heard", "Problem|Problem|NothingHeard|I didn't catch that"),
        ("no-microphone", "Problem|Problem|NoMicrophone|No microphone found"),
        ("microphone-blocked", "Problem|Problem|MicrophoneBlocked|Windows is blocking the microphone"),
        ("microphone-in-use", "Problem|Problem|MicrophoneInUse|Another app is using the microphone"),
        ("speech-model-missing", "Problem|Problem|SpeechModelMissing|Speech isn't set up yet"),
        ("screen-unavailable", "Problem|Problem|ScreenUnavailable|I can't see the screen right now"),
        ("not-connected", "Problem|Problem|AiNotConnected|Your AI isn't connected"),
        ("signed-out", "Problem|Problem|AiSignedOut|Your AI isn't connected"),
        ("offline", "Problem|Problem|Offline|No internet connection"),
        ("usage-limit", "Problem|Problem|UsageLimit|You've used all your messages*"),
        ("refused", "Problem|Problem|Refused|The AI won't answer this one"),
        ("cut-short", "Problem|Problem|CutShort|The answer stopped halfway"),
        ("nothing-usable", "Problem|Problem|NothingUsable|That answer didn't come out right"),
        ("unknown", "Problem|Problem|Unknown|Something went wrong"),
    ];

    public static int Run()
    {
        var report = new Report();
        using var back = new BackWindow.Remote();
        Thread.Sleep(600);
        if (PInvoke.GetForegroundWindow() != (HWND)back.Handle)
        {
            report.Check("set-up", false, "Windows did not let the test window come to the front, so nothing below would mean anything.");
            return report.ExitCode;
        }

        back.Ask("fullscreen");
        Thread.Sleep(800);
        PInvoke.SHQueryUserNotificationState(out var before);
        using var app = new RemoteIsland("--demo", "--obey");
        InFullScreen(app, back, before.ToString(), report);
        back.Ask("windowed");
        var early = Idle(app);
        GoesThroughEveryState(app, back, report);
        Keyboard(app, back, report);
        app.Ask("step dot");
        var late = Idle(app);
        app.Process.Refresh();
        report.Check("idle", late < 1, $"{late:F2}% of one processor core while nothing goes on, goal 1; {early:F2}% in the first seconds of the program; " +
            $"{app.Process.PrivateMemorySize64 / 1048576.0:F0} MB of memory of its own");
        // Some states are failures on purpose, and the core reports those as warnings.
        var faults = app.Complaints.Split('\n').Where(l => l.Contains(" Error: ", StringComparison.Ordinal) || l.Contains("Exception", StringComparison.Ordinal)).ToArray();
        report.Check("no-faults", faults.Length == 0, faults.Length == 0 ? "the app met none" : string.Join(' ', faults));
        return report.ExitCode;
    }

    private static void InFullScreen(RemoteIsland app, BackWindow.Remote back, string before, Report report)
    {
        var shown = WaitFor(app, "Line|Idle||");
        Thread.Sleep(500);
        var line = app.Where().Place;
        PInvoke.SHQueryUserNotificationState(out var now);
        var losses = back.Losses;
        app.Ask("step listening");
        var grown = WaitFor(app, "Listening|*");
        Thread.Sleep(500);
        var pill = app.Where().Place;
        app.Ask("step dot");
        var again = WaitFor(app, "Line|Idle||");
        var stays = PInvoke.GetForegroundWindow() == (HWND)back.Handle && back.Losses == losses;
        report.Check("full-screen", shown.Ok && grown.Ok && again.Ok && stays && now.ToString() == before && line.Y == 0 && line.Height <= 8,
            $"a line of {line.Width:F0}x{line.Height:F0} px at the very top; while talking {pill.Width:F0}x{pill.Height:F0}, then a line again: {again.Ok}; " +
            $"the full-screen window stays in front: {stays}{(stays ? "" : $" (it went to {back.Ask("taker")}, the island is {app.ProcessId})")}; Windows reports {before} before, {now} with the island");
    }

    /// <returns>How much of one processor core it uses while it shows its dot, in percent.</returns>
    private static double Idle(RemoteIsland app)
    {
        WaitFor(app, "Dot|Idle||");
        Thread.Sleep(1000);
        var process = app.Process;
        process.Refresh();
        var (from, clock) = (process.TotalProcessorTime, Stopwatch.StartNew());
        Thread.Sleep(10_000);
        process.Refresh();
        return (process.TotalProcessorTime - from).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100;
    }

    private static void GoesThroughEveryState(RemoteIsland app, BackWindow.Remote back, Report report)
    {
        var losses = back.Losses;
        var wrong = new List<string>();
        var taker = "";
        foreach (var (step, expected) in Expected)
        {
            app.Ask($"step {step}");
            var (isRight, shown) = WaitFor(app, expected);
            if (!isRight)
            {
                wrong.Add($"{step} shows {shown}");
            }

            if (taker.Length == 0 && back.Losses != losses)
            {
                taker = $"; first at {step}, to {back.Ask("taker")} (the island is {app.ProcessId})";
            }
        }

        report.Check("states", wrong.Count == 0 && app.Ask("steps").Split(' ').Length == Expected.Length,
            $"{Expected.Length - wrong.Count} of {Expected.Length} as they should be{string.Concat(wrong.Select(w => "; " + w))}");
        report.Check("states-focus", back.Losses == losses, $"the test window lost the front or the keyboard {back.Losses - losses} times during them{taker}");
    }

    private static void Keyboard(RemoteIsland app, BackWindow.Remote back, Report report)
    {
        app.Ask("step dot");
        WaitFor(app, "Dot|Idle||");
        back.Ask("front");
        back.Ask($"allow {app.ProcessId}");
        app.Ask("click");
        WaitFor(app, "Open|Idle||");
        Thread.Sleep(400);
        var hasKeyboard = PInvoke.GetForegroundWindow() == (HWND)app.Handle;
        var names = new List<string> { app.Ask("focused") };
        for (var i = 0; i < 2; i++)
        {
            Press(0x09);
            Thread.Sleep(150);
            names.Add(app.Ask("focused"));
        }

        Press(0x1B);
        var closed = WaitFor(app, "Dot|Idle||");
        Thread.Sleep(200);
        var given = PInvoke.GetForegroundWindow() == (HWND)back.Handle;
        report.Check("keyboard", hasKeyboard && names is ["Ask anything…", "Settings", "Ask anything…"], $"the Tab key reaches: {string.Join(", ", names)}");
        report.Check("esc", closed.Ok && given, $"closes the island: {closed.Ok}; the window that had the keyboard has it again: {given}");
    }

    /// <summary>A key as a message to our own window, not as a real key press.</summary>
    private static void Press(int key)
    {
        IslandNative.PostMessage(IslandNative.Focus(), 0x100, key, 0x00010001);
        IslandNative.PostMessage(IslandNative.Focus(), 0x101, key, unchecked((nint)0xC0010001));
    }

    private static (bool Ok, string Shown) WaitFor(RemoteIsland app, string expected)
    {
        var parts = expected.Split('*');
        var shown = "";
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 7000; Thread.Sleep(30))
        {
            shown = string.Join('|', app.Ask("shown").Split('|').Take(4));
            if (parts.Length > 1 ? shown.StartsWith(parts[0], StringComparison.Ordinal) : shown == expected)
            {
                return (true, shown);
            }
        }

        return (false, shown);
    }
}
