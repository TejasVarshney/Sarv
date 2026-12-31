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
        ("saved", "Notice|Idle||Saved"),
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
        Typing(app, back, report);
        app.Ask("step dot");
        var late = Idle(app);
        app.Process.Refresh();
        report.Check("idle", Math.Max(early, late) < 1, $"{late:F2}% of one processor core while nothing goes on, goal 1; {early:F2}% in the first seconds of the program, before all the states; " +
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

        // Windows counts processor time in steps of 15.6 ms, far too coarse here. Cycles are exact, and a loop of our own
        // that does nothing else tells how many of them one core makes.
        var app0 = Cycles(app.Process);
        Thread.Sleep(10_000);
        var used = Cycles(app.Process) - app0;
        using var self = Process.GetCurrentProcess();
        var self0 = Cycles(self);
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 500;)
        {
        }

        return used / ((Cycles(self) - self0) * 20.0) * 100;

        static ulong Cycles(Process of) =>
            IslandNative.QueryProcessCycleTime(of.Handle, out var cycles) ? cycles : throw new InvalidOperationException("Windows does not count.");
    }

    private static void GoesThroughEveryState(RemoteIsland app, BackWindow.Remote back, Report report)
    {
        var losses = back.Losses;
        var wrong = new List<string>();
        var taker = "";
        var clear = new List<string>();
        foreach (var (step, expected) in Expected)
        {
            app.Ask($"step {step}");
            var (isRight, shown) = WaitFor(app, expected);
            if (!isRight)
            {
                wrong.Add($"{step} shows {shown}");
            }

            if (step is "drawings" or "open")
            {
                Thread.Sleep(600);
                clear.Add(app.Ask("button Clear"));
            }

            if (taker.Length == 0 && back.Losses != losses)
            {
                taker = $"; first at {step}, to {back.Ask("taker")} (the island is {app.ProcessId})";
            }
        }

        report.Check("states", wrong.Count == 0 && app.Ask("steps").Split(' ').Length == Expected.Length,
            $"{Expected.Length - wrong.Count} of {Expected.Length} as they should be{string.Concat(wrong.Select(w => "; " + w))}");
        report.Check("buttons-stay", clear.Distinct().Count() == 1 && clear[0].Length > 1, $"Clear is at {string.Join(", and once the island opened under the pointer at ", clear)}");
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

    private static void Typing(RemoteIsland app, BackWindow.Remote back, Report report)
    {
        const string half = "Why is the sky";
        Click("dot", "Dot|Idle||");
        app.Ask($"type {half}");
        app.Ask($"go-to {back.Handle}");
        WaitFor(app, "Dot|Idle||");
        Click("dot", "Dot|Idle||");
        var kept = app.Ask("typed");
        report.Check("draft", kept == half, $"after a look at another window the text box has \"{kept}\"");

        // Done without an AI, so it is over almost before it began.
        var (rounds, right) = (12, 0);
        for (var i = 0; i < rounds; i++)
        {
            Click("dot", "Dot|Idle||");
            app.Ask("type clear that");
            Press(0x0D);
            Thread.Sleep(350);
            right += app.Ask("shown").StartsWith("Dot|Idle", StringComparison.Ordinal) && PInvoke.GetForegroundWindow() == (HWND)back.Handle ? 1 : 0;
            Press(0x1B);
            Thread.Sleep(100);
        }

        report.Check("short-question", right == rounds, $"after \"clear that\" the island closes and gives the keyboard back {right} of {rounds} times");

        Click("nothing-heard", "Problem|*");
        var box = app.Ask("shown").Split('|')[4];
        var typing = app.Ask("focused");
        report.Check("message-typing", box == "True" && typing == "Ask anything…", $"a click on \"I didn't catch that\" gives a text box: {box}; the keyboard is in: {typing}");
        Press(0x1B);

        // Whoever wants to copy the details needs the keyboard, and clicks on them for that.
        app.Ask("step dot");
        WaitFor(app, "Dot|Idle||");
        app.Ask("step unknown");
        WaitFor(app, "Problem|*");
        app.Ask("more");
        Thread.Sleep(300);
        var (open, low) = (app.Ask("details"), app.Where().Place.Height);
        back.Ask("front");
        back.Ask($"allow {app.ProcessId}");
        app.Ask("click");
        Thread.Sleep(600);
        var (still, lower) = (app.Ask("details"), app.Where().Place.Height);
        report.Check("details-stay", open == "True" && still == "True" && lower > low, $"open: {open}; after a click on them: {still}; the pill was {low:F0} px high and is {lower:F0} with the text box");
        Press(0x1B);

        void Click(string step, string shown)
        {
            app.Ask($"step {step}");
            WaitFor(app, shown);
            back.Ask("front");
            back.Ask($"allow {app.ProcessId}");
            app.Ask("click");
            Thread.Sleep(350);
        }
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
