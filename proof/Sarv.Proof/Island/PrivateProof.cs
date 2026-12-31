using System.Globalization;
using Sarv.Core.Geometry;
using Sarv.Windows;

namespace Sarv.Proof.Island;

/// <summary>
/// A picture for an AI must not show what the student types into Sarv, such as a key: the search for password fields
/// leaves our own windows out. So none of them may be in a picture at all, also not the lists and hints they open.
/// </summary>
internal static class PrivateProof
{
    public static int Run()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var back = new BackWindow.Remote();
        Thread.Sleep(500);
        var alone = Picture();
        using var app = new Remote();
        Thread.Sleep(300);
        app.Ask("theme dark");
        app.Ask("age Under13");
        foreach (var (name, orders, least) in new (string, string[], int)[]
        {
            ("the key's page", ["page Ai"], 1), ("a list and a hint", ["open-list"], 3), ("a question", ["page Privacy", "ask-to-delete"], 1),
            ("the first start", ["card Ai"], 1),
        })
        {
            var window = orders.Select(app.Ask).ToList().Select(a => nint.TryParse(a, CultureInfo.InvariantCulture, out var w) ? w : 0).Max();
            Thread.Sleep(700);
            var windows = IslandNative.WindowsOf(app.ProcessId);
            var seen = windows.Where(w => !w.IsLeftOut).ToList();
            var now = Picture();
            var strange = windows.Sum(w => Strange(now, alone, IslandNative.VisiblePart(w.Window)!.Value));
            report.Check(name, windows.Count >= least && seen.Count == 0 && strange == 0,
                $"{windows.Count} windows ({string.Join(", ", windows.Select(w => w.Class))}), {seen.Count} not left out; {strange} points of them in the picture");
        }

        return report.ExitCode;

        CapturedFrame Picture()
        {
            using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
            return capture.Capture(monitor);
        }
    }

    /// <summary>Points that are not as in the picture of the window behind alone.</summary>
    private static int Strange(CapturedFrame now, CapturedFrame alone, RectD at)
    {
        var strange = 0;
        for (var y = (int)Math.Max(0, at.Y); y < Math.Min(now.Height, at.Bottom); y += 3)
        {
            for (var x = (int)Math.Max(0, at.X); x < Math.Min(now.Width, at.Right); x += 3)
            {
                var i = (y * now.Stride) + (x * 4);
                strange += Enumerable.Range(0, 3).Any(c => Math.Abs(now.Bgra[i + c] - alone.Bgra[i + c]) > 6) ? 1 : 0;
            }
        }

        return strange;
    }

    private sealed class Remote : RemoteSarv
    {
        public Remote()
            : base("--test-windows", "--obey") => Answer();
    }
}
