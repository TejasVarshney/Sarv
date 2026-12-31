using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Proof.Island;
using Sarv.Shell.Logic;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.System.Diagnostics.ToolHelp;

namespace Sarv.Proof.Whole;

/// <summary>One question to the program that students get, over our own test page. Only a person can press its keys.</summary>
internal static class AppProof
{
    public static int Run(string connection, string model)
    {
        OurPicture.ForgetCallingSession();
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "app-test"));
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true); // from an earlier run of this check
        }

        var folders = new SarvFolders(Path.Combine(folder, "private"), Path.Combine(folder, "saved"));
        Directory.CreateDirectory(folders.Private);
        File.WriteAllText(folders.Settings, $$"""{ "Age": "Adult", "Quick": { "ConnectionId": "{{connection}}", "Model": "{{model}}" } }""");
        File.WriteAllText(folders.FirstStart, "Over");

        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var page = new StageWindow.Remote(monitor.Bounds, StageWindow.Plant);
        using var app = new RemoteSarv("--folder", folder, "--obey");
        WholeRun.WaitUntil(() => app.Ask("ready") == "True", TimeSpan.FromSeconds(10));

        app.Ask($"hear {Path.Combine(OurPicture.Tools, "recordings", "q1-english.wav")}");
        WholeRun.WaitUntil(() => app.Ask("heard").Length > 0, TimeSpan.FromSeconds(40));
        var heard = app.Ask("heard").Split(' ', 2);
        report.Check("speech", int.Parse(heard[0]) is > 0 and < 1500 && heard[1].Contains("nucleus", StringComparison.OrdinalIgnoreCase), $"\"{heard[1]}\" after {heard[0]} ms");

        var before = Picture(monitor);
        if (!OurPicture.IsOurPicture(before, StageWindow.PlantAt(0)))
        {
            Console.WriteLine("STOPPED: something else is on the screen. Nothing was sent.");
            app.Tell("quit");
            return 1;
        }

        var clock = Stopwatch.StartNew();
        app.Ask("ask Where is the nucleus? Circle it.");
        WholeRun.WaitUntil(() => app.Ask("teacher").StartsWith("Answering", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        var began = clock.Elapsed;
        WholeRun.WaitUntil(() => app.Ask("teacher") is var now && (now == "Idle" || now.StartsWith("Problem", StringComparison.Ordinal)), TimeSpan.FromSeconds(60));
        var ended = app.Ask("teacher");
        Thread.Sleep(300);
        var place = PlantCell.Named("nucleus")!.Places[0].Inflate(30);
        var ink = Changed(before, Picture(monitor), place);
        report.Check("answer", ended == "Idle" && ink > 500 && app.Ask("shown") is "Drawings" or "Line",
            $"ends as {ended}, began after {began.TotalSeconds:F1} s (with the start of the agent); {ink} px of ink round the nucleus; the island shows {app.Ask("shown")}");

        var helpers = Children(app.ProcessId);
        clock.Restart();
        app.Ask("save");
        app.Tell("quit"); // At once, while it still saves.
        var hasEnded = app.Process.WaitForExit(10_000);
        var took = clock.Elapsed;
        Thread.Sleep(500);
        var left = helpers.Where(IsRunning).ToArray();
        report.Check("quit", hasEnded && helpers.Count > 0 && left.Length == 0, $"ended after {took.TotalSeconds:F1} s; {helpers.Count} programs belonged to it, {left.Length} still run");

        var files = Directory.Exists(folders.Saved) ? Directory.GetFiles(folders.Saved).Select(Path.GetExtension).Order().ToArray() : [];
        report.Check("saved", files is [".png", ".sarv"], $"saved right before Quit: {(files.Length > 0 ? string.Join(" ", files) : "nothing")}");
        return report.ExitCode;
    }

    internal static CapturedFrame Picture(MonitorInfo monitor)
    {
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        return capture.Capture(monitor);
    }

    /// <summary>All programs that this one started, and those that they started.</summary>
    private static unsafe List<(int Id, DateTime Started)> Children(int parent)
    {
        var all = new List<(int Id, int Parent)>();
        using (var list = PInvoke.CreateToolhelp32Snapshot_SafeHandle(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0))
        {
            var one = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
            for (var more = PInvoke.Process32FirstW(list, ref one); more; more = PInvoke.Process32NextW(list, ref one))
            {
                all.Add(((int)one.th32ProcessID, (int)one.th32ParentProcessID));
            }
        }

        var found = new List<int> { parent };
        for (var i = 0; i < found.Count; i++)
        {
            found.AddRange(all.Where(p => p.Parent == found[i] && !found.Contains(p.Id)).Select(p => p.Id));
        }

        return [.. found.Skip(1).Select(id => (id, StartOf(id))).Where(p => p.Item2 is not null).Select(p => (p.id, p.Item2!.Value))];
    }

    private static bool IsRunning((int Id, DateTime Started) program) => StartOf(program.Id) == program.Started;

    /// <summary>Windows gives numbers of ended programs to new ones, so the start is needed too.</summary>
    private static DateTime? StartOf(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.HasExited ? null : process.StartTime;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    internal static int Changed(CapturedFrame before, CapturedFrame now, RectD at)
    {
        var count = 0;
        for (var y = (int)at.Y; y < at.Bottom; y++)
        {
            for (var x = (int)at.X; x < at.Right; x++)
            {
                var (a, b) = ((y * before.Stride) + (x * 4), (y * now.Stride) + (x * 4));
                count += Enumerable.Range(0, 3).Any(c => Math.Abs(before.Bgra[a + c] - now.Bgra[b + c]) > 40) ? 1 : 0;
            }
        }

        return count;
    }
}
