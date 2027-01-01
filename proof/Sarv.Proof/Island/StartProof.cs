using System.Diagnostics;
using Microsoft.Win32;

namespace Sarv.Proof.Island;

/// <summary>Starts the app as a student does, but with a folder of its own, so that the owner's settings are never touched.</summary>
internal static class StartProof
{
    private const int Retry = 4, Cancel = 2;

    public static int Run()
    {
        var report = new Report();
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "start-test"));
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true); // from an earlier run of this check
        }

        var (settings, log) = (Path.Combine(folder, "private", "settings.json"), Path.Combine(folder, "private", "log.txt"));
        var startUp = StartUpList();
        string[] words = ["--folder", folder, "--obey"];

        using (var back = new BackWindow.Remote())
        using (var app = new RemoteSarv(words))
        {
            var windows = app.Ask("windows").Split(' ');
            Thread.Sleep(700);
            var first = nint.Parse(windows[2]);
            var isAbove = IslandNative.VisiblePart(first) is { } place && Pictures.IsOurs(place, first, first);
            report.Check("first-in-front", isAbove, $"another program's window has the front; the first start is above it at every point: {isAbove}");
            var seen = IslandNative.WindowsOf(app.ProcessId);
            report.Check("out-of-pictures", seen.Count >= 2 && seen.All(w => w.IsLeftOut), $"{seen.Count(w => w.IsLeftOut)} of {seen.Count} windows of the app are left out of pictures");
            report.Check("first-start", windows[2] != "0" && app.Ask("settings") == "NotAsked False", $"its cards come: {windows[2] != "0"}; settings: {app.Ask("settings")}");
            report.Check("quit-early", Quits(app), "ends when told to, in the middle of the first start");
        }

        // Without a key for this AI, nothing can be sent, even if the owner holds the shortcut meanwhile.
        File.WriteAllText(settings, """{ "Age": "Adult", "Level": "PhD", "Quick": { "ConnectionId": "api", "Model": "none" } }""");
        File.WriteAllText(Path.Combine(folder, "private", "first-start.txt"), "Over");
        using (var app = new RemoteSarv(words))
        {
            var windows = app.Ask("windows").Split(' ');
            var isReady = WaitFor(app, "ready", "True");
            var started = DateTime.Now - app.Process.StartTime;
            report.Check("start", isReady && started < TimeSpan.FromSeconds(1.5), $"the island is on the screen and the key works {started.TotalSeconds:F2} s after the program began");
            report.Check("on-top", IslandNative.StaysOnTop(nint.Parse(windows[0])), "the island stays above all ordinary windows");
            var before = app.Ask("shown");
            app.Ask("start-with-windows");
            report.Check("start-up-setting", app.Ask("settings") == "Adult True" && startUp == StartUpList(), "a check that switches it on does not touch Windows' start-up list");
            app.Ask("start-with-windows");
            var clock = Stopwatch.StartNew();
            using (var second = new RemoteSarv(words))
            {
                var ended = second.Process.WaitForExit(10_000);
                var took = clock.Elapsed;
                report.Check("second-copy", windows[2] == "0" && before is "Dot" or "Line" && ended && WaitFor(app, "shown", "Open"),
                    $"the second ended by itself: {ended}, after {took.TotalSeconds:F1} s; the first showed {before}, then {app.Ask("shown")}");
            }

            // What Windows sends when the icon is clicked.
            var icon = nint.Parse(windows[1]);
            app.Ask("pause");
            var paused = app.Ask("paused");
            app.Ask("pause");
            WaitFor(app, "shown", before);
            IslandNative.PostMessage(icon, 0x8001, 0, 0x400);
            report.Check("icon", paused == "True" && WaitFor(app, "shown", "Open"), $"pauses: {paused}; a click on it opens the island: {app.Ask("shown")}");

            app.Ask("fault");
            var lives = app.Ask("shown");
            report.Check("quit", lives.Length > 0 && Quits(app) && !IslandNative.IsWindow(icon), "goes on after a fault on the app's thread, and ends when told to");
        }

        using (var hold = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            using var app = new RemoteSarv(words);
            var message = WaitForMessage(app);
            IslandNative.PostMessage(message, 0x111, Retry, 0);
            Thread.Sleep(1500);
            var again = WaitForMessage(app);
            hold.Dispose();
            IslandNative.PostMessage(again, 0x111, Retry, 0);
            var now = app.Ask("settings");
            report.Check("held-settings", message != 0 && again != 0 && now == "Adult False",
                $"says so: {message != 0}; still held after trying again: {again != 0}; free: starts with {now}");
            Quits(app);
        }

        using (var hold = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            using var app = new RemoteSarv(words);
            IslandNative.PostMessage(WaitForMessage(app), 0x111, Cancel, 0);
            report.Check("held-given-up", app.Process.WaitForExit(5000), "ends without touching them when the student gives up");
        }

        var text = File.ReadAllText(settings);
        report.Check("settings-kept", text.Contains("PhD", StringComparison.Ordinal), "the file is as it was");
        CheckLog(report, File.ReadAllLines(log));

        // The shared models of the developers must stay, and so must what the student saved.
        var models = Directory.CreateDirectory(Path.Combine(folder, "private", "models")).FullName;
        File.WriteAllText(Path.Combine(models, "ggml-small-q5_1.bin"), "not a model");
        var drawing = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "saved")).FullName, "mine.sarv");
        File.WriteAllText(drawing, "");
        var shared = Directory.GetFiles(Environment.GetEnvironmentVariable("SARV_MODELS")!).Length;
        using (var app = new RemoteSarv(words))
        {
            app.Ask("delete-everything");
            var isFirst = WaitFor(app, "settings", "NotAsked False");
            Thread.Sleep(500);
            var left = Directory.GetFiles(Path.Combine(folder, "private"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Where(f => f != "log.txt").ToArray();
            report.Check("delete-everything", isFirst && left.Length == 0 && app.Ask("windows").Split(' ')[2] != "0" && File.Exists(drawing)
                && Directory.GetFiles(Environment.GetEnvironmentVariable("SARV_MODELS")!).Length == shared,
                $"starts as on the first day: {isFirst}; left: {(left.Length == 0 ? "nothing" : string.Join(", ", left))}; the saved drawing and the shared models are still there");
            Quits(app);
        }

        var here = Path.GetDirectoryName(RemoteSarv.Program)!;
        var standIns = Directory.GetFiles(here, "*Fakes*");
        report.Check("no-stand-ins", standIns.Length == 0, $"files of stand-ins in the students' program: {standIns.Length}");

        report.Check("start-up-list", startUp == StartUpList(), "Windows' start-up list is as before");
        return report.ExitCode;
    }

    private static void CheckLog(Report report, string[] lines)
    {
        var notes = new[] { "Started", "Ready", "AskedToOpenByAnotherCopy", "Paused", "GoesOn", "SettingsAreHeld", "Quit" };
        var missing = notes.Where(n => !lines.Any(l => l.EndsWith(" " + n, StringComparison.Ordinal))).ToArray();
        var fault = lines.Any(l => l.Contains("InvalidOperationException", StringComparison.Ordinal));
        var tells = lines.Any(l => l.Contains("volcano", StringComparison.OrdinalIgnoreCase));
        report.Check("log", missing.Length == 0 && fault && !tells, $"{lines.Length} lines; missing: {(missing.Length == 0 ? "none" : string.Join(", ", missing))}; the fault is in it: {fault}, its message: {tells}");
    }

    private static string StartUpList()
    {
        using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        return run is null ? "" : string.Join('|', run.GetValueNames().Order());
    }

    private static bool Quits(RemoteSarv app)
    {
        app.Tell("quit");
        return app.Process.WaitForExit(6000);
    }

    private static bool WaitFor(RemoteSarv app, string order, string answer)
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 10_000; Thread.Sleep(50))
        {
            if (app.Ask(order) == answer)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Windows' own message window, once the app shows one.</summary>
    private static nint WaitForMessage(RemoteSarv app)
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 8000; Thread.Sleep(50))
        {
            if (IslandNative.WindowOf(app.ProcessId, "#32770") is var found and not 0)
            {
                return found;
            }
        }

        return 0;
    }
}
