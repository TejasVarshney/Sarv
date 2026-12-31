using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Windows;
using Sarv.Windows.Seeing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Sarv.Proof;

/// <summary>
/// The same question for a page in a real browser, which answers slowly and only learns to answer when it is first asked.
/// The page is ours and local. Its password fields are blue, and nothing else on it is.
/// </summary>
internal static class BrowserPasswordProof
{
    private const string Edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
    private const int Pictures = 12;

    public static async Task<int> Run()
    {
        if (!File.Exists(Edge))
        {
            Console.WriteLine("Edge is not on this PC.");
            return 2;
        }

        var report = new Report();
        foreach (var (how, paragraphs) in new[] { ("short page", 20), ("long page", 4000) })
        {
            await Measure(report, how, paragraphs);
        }

        return report.ExitCode;
    }

    private static async Task Measure(Report report, string how, int paragraphs)
    {
        var folder = Directory.CreateTempSubdirectory("sarv-edge-").FullName;
        var page = Path.Combine(folder, "page.html");
        const string field = "position:fixed;width:400px;height:60px;border:0;color:#fff;font-size:30px;background:#0000ff";
        File.WriteAllText(page, $"""
            <!doctype html><title>Sarv test page</title><body style="background:#e8f4e0;font:18px sans-serif">
            <input type="password" value="made up words" style="{field};left:200px;top:300px">
            <input type="password" value="made up words" style="{field};left:800px;top:-30px">
            {string.Concat(Enumerable.Range(0, paragraphs).Select(i => $"<p>Line {i} about <b>cells</b> and <a href='#'>roots</a>.</p>"))}
            """);
        using var browser = Process.Start(new ProcessStartInfo(Edge,
        [
            $"--user-data-dir={Path.Combine(folder, "profile")}", "--no-first-run", "--no-default-browser-check", "--disable-sync",
            "--disable-background-networking", "--disable-component-update", "--force-color-profile=srgb", "--start-fullscreen", new Uri(page).AbsoluteUri,
        ]) { UseShellExecute = false })!;
        try
        {
            var monitor = Monitors.All().Single(m => m.IsPrimary);
            using var windows = new WindowTracker();
            using var plain = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
            var until = Stopwatch.StartNew();
            while (CountBlue(plain.Capture(monitor)) < 10_000 && until.Elapsed < TimeSpan.FromSeconds(12))
            {
                PutOnTop(windows, browser.Id);
                await Task.Delay(200);
            }

            var seen = CountBlue(plain.Capture(monitor));
            report.Check($"seen ({how})", seen >= 10_000, $"a normal picture shows {seen} pixels of the password fields");

            if (seen < 10_000)
            {
                var middle = plain.Capture(monitor);
                var at = (330 * middle.Stride) + (400 * 4);
                Report.Info("instead", $"Edge {(browser.HasExited ? "has ended" : "runs")}; the colour there is {middle.Bgra[at + 2]},{middle.Bgra[at + 1]},{middle.Bgra[at]}; "
                    + $"windows: {string.Join("; ", windows.All().Select((w, i) => $"{i} {(w.Minimised ? "minimised " : "")}{PictureProof.Describe(w, 0)}").Where((d, i) => i < 3 || d.Contains("msedge")))}");
                return;
            }

            using var reader = new ScreenReader(() => null, m => new GraphicsCaptureFrameSource(m), windows, TimeProvider.System);
            var (blue, times) = (new List<int>(), new List<double>());
            using var late = new LateSearches();
            Trace.Listeners.Add(late);
            for (var i = 0; i < Pictures; i++)
            {
                reader.Prepare();
                await Task.Delay(300);
                var clock = Stopwatch.StartNew();
                var picture = await reader.TakeAsync(monitor, default);
                times.Add(clock.Elapsed.TotalMilliseconds);
                blue.Add(CountBlue(PictureProof.Decode(await picture.FullPng, monitor)));
            }

            report.Check($"first ({how})", blue[0] == 0, $"in the first picture ever of this browser, {blue[0]} pixels of the fields were left");
            report.Check($"later ({how})", blue.Skip(1).All(b => b == 0), $"in the next {Pictures - 1}: {string.Join(' ', blue.Skip(1))}");
            Trace.Listeners.Remove(late);

            // These are black only where a field was when the key went down. One that was scrolled since could be seen.
            Report.Info($"in time ({how})", $"the search ran out of time for {late.Count} of {Pictures} pictures");
            Report.Info($"time ({how})", $"first {times[0]:F0} ms, then longest {times.Skip(1).Max():F0} ms, median {times.Skip(1).Order().ElementAt(Pictures / 2):F0}");
        }
        finally
        {
            browser.Kill(entireProcessTree: true);
            browser.WaitForExit(5000);
            await Task.Delay(500);
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"This folder could not be deleted: {folder}");
            }
        }
    }

    private sealed class LateSearches : TraceListener
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (message?.Contains("Not every window could be searched", StringComparison.Ordinal) == true)
            {
                Interlocked.Increment(ref _count);
            }
        }
    }

    /// <summary>Windows opens programs behind the others when the student is busy elsewhere.</summary>
    private static unsafe void PutOnTop(WindowTracker windows, int program)
    {
        const uint noSizeNoMoveNoFocus = 0x13;
        foreach (var window in windows.All())
        {
            uint process = 0;
            _ = PInvoke.GetWindowThreadProcessId((HWND)(nint)window.Id, &process);
            if (process == program)
            {
                SetWindowPos((nint)window.Id, -1, 0, 0, 0, 0, noSizeNoMoveNoFocus);
            }
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    private static int CountBlue(CapturedFrame frame)
    {
        var count = 0;
        for (var i = 0; i < frame.Height * frame.Stride; i += 4)
        {
            count += frame.Bgra[i] > 240 && frame.Bgra[i + 1] < 15 && frame.Bgra[i + 2] < 15 ? 1 : 0;
        }

        return count;
    }
}
