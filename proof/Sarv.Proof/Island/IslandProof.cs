using System.Diagnostics;
using System.Drawing;
using Sarv.Core.Geometry;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof.Island;

/// <summary>Proves that the island's window leaves the student's app alone, and that its pill is clean and smooth.</summary>
internal static class IslandProof
{
    /// <summary>In units of 1/96 inch: the shapes the island really has.</summary>
    private static readonly string[] Sizes = ["44 12", "220 40", "560 40", "400 72", "180 40"];

    /// <param name="only">"window" or "motion" for one half, to look for a fault; both count as the proof.</param>
    public static int Run(string? only)
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        Report.Info("monitor", $"{monitor.Bounds.Width}x{monitor.Bounds.Height} at {monitor.Scale:P0}");
        using var back = new BackWindow.Remote();
        Thread.Sleep(600);
        PInvoke.SHQueryUserNotificationState(out var stateBefore);
        if (PInvoke.GetForegroundWindow() != (HWND)back.Handle)
        {
            report.Check("set-up", false, "Windows did not let the test window come to the front, so nothing below would mean anything.");
            return report.ExitCode;
        }

        if (only is null or "window")
        {
            using var island = new RemoteIsland();
            Thread.Sleep(500);
            LeavesAppAlone(island, back, report);
            LetsClicksPass(island, back, report);
            LetsClicksPassWhileMoving(island, back, report);
            IsNotCaptured(island, monitor, report);
            PInvoke.SHQueryUserNotificationState(out var state);
            report.Check("not-fullscreen", state == stateBefore, $"Windows reports {stateBefore} before the island, {state} with it");
            TakesAndGivesBackFocus(island, back, report);
            var card = island.Ask("card");
            report.Check("speech-card", card != "0x800000000",
                $"NVIDIA's driver is told \"{card}\" once WinUI runs; 0x800000000 would put the speech model on the slow card");
        }

        if (only is null or "motion")
        {
            using var island = new RemoteIsland("--visible-to-capture");
            Thread.Sleep(500);
            ChangesSizeSmoothly(island, back, monitor, report);
            SaveEdges(island, back, monitor, report);
        }

        return report.ExitCode;
    }

    private static void LeavesAppAlone(RemoteIsland island, BackWindow.Remote back, Report report)
    {
        var (front, focus, losses) = (PInvoke.GetForegroundWindow(), IslandNative.Focus(), back.Losses);
        var (looks, wrong) = (0, 0);
        for (var i = 0; i < 50; i++)
        {
            island.Ask($"size {Sizes[i % Sizes.Length]}");
            island.Ask($"text Change {i}: क्षेत्र and more");
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 80; Thread.Sleep(4))
            {
                looks++;
                wrong += PInvoke.GetForegroundWindow() == front && IslandNative.Focus() == focus ? 0 : 1;
            }
        }

        var lost = back.Losses - losses;
        report.Check("focus", front == (HWND)back.Handle && focus == back.Edit && wrong == 0 && lost == 0,
            $"changed at {wrong} of {looks} looks during 50 changes of size and text; the test window lost the front or the keyboard {lost} times");
    }

    private static void LetsClicksPass(RemoteIsland island, BackWindow.Remote back, Report report)
    {
        var (pass, all, onPill, shapes) = (0, 0, 0, 0);
        foreach (var size in Sizes)
        {
            island.Ask($"size {size}");
            Thread.Sleep(700);
            var (pill, corner) = island.Where();
            var points = Around(pill, corner, 2).ToArray();
            pass += points.Count(p => RootAt(p) == back.Handle);
            all += points.Length;
            shapes++;
            onPill += RootAt(new(pill.X + (pill.Width / 2), pill.Y + (pill.Height / 2))) == island.Handle ? 1 : 0;
        }

        var (shape, _) = island.Where();
        var under = (nint)PInvoke.WindowFromPoint(new Point((int)(shape.X + (shape.Width / 2)), (int)(shape.Y + (shape.Height / 2))));
        report.Check("click-on-pill", IslandNative.StaysBehindWhenClicked(under, island.Handle),
            "asked by a message, the window under the middle of the pill answers that a click does not bring it to the front");
        report.Check("click-through", pass == all && onPill == shapes,
            $"{pass} of {all} points 2 px outside the pill reach the test window, 12 for each of {shapes} shapes; the middle of the pill is the island in {onPill} of {shapes}");
    }

    /// <summary>How long a point that the pill has left, or not reached yet, still belongs to the island.</summary>
    private static void LetsClicksPassWhileMoving(RemoteIsland island, BackWindow.Remote back, Report report)
    {
        var (looks, blocked, longest) = (0, 0, 0.0);
        for (var i = 0; i < 8; i++)
        {
            island.Ask($"size {(i % 2 == 0 ? "560 72" : "44 12")}");
            var since = new Dictionary<int, TimeSpan>();
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 600;)
            {
                var pill = island.Where().Place;
                var now = clock.Elapsed;
                foreach (var side in new[] { 60, 120, 180, 240, 300 })
                {
                    // On the height of the small pill, so that only the width matters.
                    var x = pill.X + (pill.Width / 2) + side;
                    if (x <= pill.Right + 2)
                    {
                        since.Remove(side);
                        continue;
                    }

                    looks++;
                    if (RootAt(new(x, pill.Y + 6)) == back.Handle)
                    {
                        since.Remove(side);
                        continue;
                    }

                    blocked++;
                    longest = Math.Max(longest, (now - (since.TryAdd(side, now) ? now : since[side])).TotalMilliseconds);
                }
            }
        }

        report.Check("click-moving", looks > 200 && longest <= 100,
            $"while the pill moves, a point beside it belongs to the island for {longest:F0} ms at most, goal 100; {blocked} of {looks} looks at points outside the pill");
    }

    /// <summary>Twelve points: three along each long side, one at each end, and one at the middle of each corner's curve.</summary>
    private static IEnumerable<Pt> Around(RectD pill, double corner, double outside)
    {
        foreach (var share in new[] { .3, .5, .7 })
        {
            yield return new(pill.X + (pill.Width * share), pill.Y - outside);
            yield return new(pill.X + (pill.Width * share), pill.Bottom + outside);
        }

        yield return new(pill.X - outside, pill.Y + (pill.Height / 2));
        yield return new(pill.Right + outside, pill.Y + (pill.Height / 2));
        var along = (corner + outside) * Math.Sqrt(.5);
        yield return new(pill.X + corner - along, pill.Y + corner - along);
        yield return new(pill.Right - corner + along, pill.Y + corner - along);
        yield return new(pill.X + corner - along, pill.Bottom - corner + along);
        yield return new(pill.Right - corner + along, pill.Bottom - corner + along);
    }

    private static nint RootAt(Pt p) => PInvoke.GetAncestor(
        PInvoke.WindowFromPoint(new Point((int)Math.Floor(p.X), (int)Math.Floor(p.Y))), GET_ANCESTOR_FLAGS.GA_ROOT);

    private static void IsNotCaptured(RemoteIsland island, MonitorInfo monitor, Report report)
    {
        using var source = new GraphicsCaptureFrameSource(monitor);
        var (frames, seen) = (0, 0);
        island.Ask($"size {Sizes[2]}");
        for (var i = 0; i < 12; i++)
        {
            island.Ask($"size {Sizes[i % Sizes.Length]}");
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 250;)
            {
                if (source.TryNext(TimeSpan.FromMilliseconds(50), out var frame) == FrameStatus.Ok)
                {
                    frames++;
                    seen += Crop.Of(frame!, island.Where().Place, 10).IsPlain(BackWindow.Light) ? 0 : 1;
                }
            }
        }

        // An invisible island changes nothing, so Windows may send few pictures. The first one always comes.
        report.Check("left-out", frames > 0 && seen == 0, $"the island shows in {seen} of {frames} pictures of the screen taken while it changed size 12 times");
    }

    private static void TakesAndGivesBackFocus(RemoteIsland island, BackWindow.Remote back, Report report)
    {
        back.Ask($"allow {island.ProcessId}");
        island.Ask("size 400 72");
        island.Ask("open");
        Thread.Sleep(400);
        var taken = PInvoke.GetForegroundWindow() == (HWND)island.Handle && island.Ask("typing") == "yes";
        island.Ask("close");
        Thread.Sleep(400);
        var given = PInvoke.GetForegroundWindow() == (HWND)back.Handle && IslandNative.Focus() == back.Edit;
        report.Check("text-box", taken && given,
            $"the text box gets the keyboard: {taken}; closing gives it back to the window that had it: {given} (asked for in code; a real click is for a person)");
    }

    private static void ChangesSizeSmoothly(RemoteIsland island, BackWindow.Remote back, MonitorInfo monitor, Report report)
    {
        // The content is one block of magenta, larger than any pill, so anything outside the shape shows at once.
        island.Ask("state block");
        var middle = monitor.Bounds.X + (monitor.Bounds.Width / 2);
        var (gaps, reads, ticks) = (new List<double>(), new List<double>(), new List<double>());
        var late = new List<string>();
        using (var row = new ScreenRow((int)middle - 400, (int)(monitor.Bounds.Y + (18 * monitor.Scale)), 800))
        {
            for (var i = 0; i < 16; i++)
            {
                var end = (i % 2 == 0 ? 560 : 44) * monitor.Scale;
                island.Ask("ticks");
                island.Ask($"size {(i % 2 == 0 ? "560 72" : "44 12")}");
                var (width, changed, read) = (-1, TimeSpan.Zero, TimeSpan.Zero);
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 400;)
                {
                    var (shown, at) = row.Next();
                    var now = shown.NotPlainWidth(BackWindow.Light);
                    if (read != TimeSpan.Zero)
                    {
                        reads.Add((at - read).TotalMilliseconds);
                    }

                    read = at;
                    if (now == width)
                    {
                        continue;
                    }

                    // Towards its end the pill moves less than this can see between two looks, so equal widths say
                    // nothing there. With 40 pixels to go it still moves 5 pixels in a refresh of 6 ms.
                    if (width >= 0 && changed != TimeSpan.Zero && Math.Abs(width - end) > 40)
                    {
                        gaps.Add((at - changed).TotalMilliseconds);
                        if (gaps[^1] > 17.5)
                        {
                            late.Add($"{gaps[^1]:F0} ms from {width} to {now} px after {clock.ElapsedMilliseconds} ms");
                        }
                    }

                    (width, changed) = (now, width >= 0 ? at : TimeSpan.Zero);
                }

                ticks.AddRange(island.Ask("ticks").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture)));
                Thread.Sleep(100);
            }
        }

        Calibrate(monitor);
        Report.Info("the check itself", $"looked every {At(reads, .5):F1} ms, 95% within {At(reads, .95):F1}");
        Report.Info("app's frames", $"95% of gaps within {At(ticks, .95):F1} ms, median {At(ticks, .5):F1}, longest {At(ticks, 1):F1}, of {ticks.Count}");
        report.Check("smooth", gaps.Count > 100 && At(gaps, .95) <= 17.5,
            $"95% of the gaps between sizes on the screen within {At(gaps, .95):F1} ms; median {At(gaps, .5):F1}, longest {At(gaps, 1):F1}, {gaps.Count} gaps in 16 changes");
        if (late.Count > 0)
        {
            Report.Info("late", string.Join("; ", late.Take(8)));
        }

        StaysInside(island, back, monitor, report);
    }

    /// <summary>What the same look at the screen says about stage 0's overlay, which draws at every refresh.</summary>
    private static void Calibrate(MonitorInfo monitor)
    {
        using var overlay = new Sarv.Overlay.OverlayWindow(monitor);
        overlay.Show();
        var (finished, drawn) = (false, 0);
        var drawing = new Thread(() =>
        {
            var clock = Stopwatch.StartNew();
            while (!Volatile.Read(ref finished))
            {
                overlay.Render(context =>
                {
                    // To and fro at 1000 pixels a second.
                    var width = (float)(100 + Math.Abs(((clock.Elapsed.TotalSeconds * 1000) % 1200) - 600));
                    using var brush = context.CreateSolidColorBrush(new Vortice.Mathematics.Color4(0, 0, 0, 1));
                    context.FillRectangle(new Vortice.Mathematics.Rect(((float)monitor.Bounds.Width / 2) - (width / 2), 200, width, 40), brush);
                });
                drawn++;
            }
        });
        drawing.Start();
        Thread.Sleep(400);
        var (gaps, before, changed, start) = (new List<double>(), -1, TimeSpan.Zero, drawn);
        using var row = new ScreenRow((int)(monitor.Bounds.X + (monitor.Bounds.Width / 2)) - 400, (int)monitor.Bounds.Y + 220, 800);
        var time = Stopwatch.StartNew();
        while (time.ElapsedMilliseconds < 1500)
        {
            var (shown, at) = row.Next();
            var width = shown.NotPlainWidth(BackWindow.Light);
            if (width != before)
            {
                gaps.Add((at - changed).TotalMilliseconds);
                (before, changed) = (width, at);
            }
        }

        var rate = (drawn - start) / time.Elapsed.TotalSeconds;
        Volatile.Write(ref finished, true);
        drawing.Join();
        Report.Info("calibration", $"an overlay drawing {rate:F0} frames a second seems to change every {At(gaps, .5):F1} ms, 95% within {At(gaps, .95):F1}");
    }

    private static double At(List<double> of, double share) => of.Count == 0 ? double.NaN : of.Order().ElementAt((int)((of.Count - 1) * share));

    private static void StaysInside(RemoteIsland island, BackWindow.Remote back, MonitorInfo monitor, Report report)
    {
        // Below the first rows, where Windows draws the edge of a maximised window.
        var area = new RectD(monitor.Bounds.X + (monitor.Bounds.Width / 2) - 400, monitor.Bounds.Y + 4, 800, 140);
        var folder = Pictures.Folder("outside");
        var (outside, pictures) = (0, 0);
        using var source = new GraphicsCaptureFrameSource(monitor);
        for (var i = 0; i < 16; i++)
        {
            island.Ask($"size {(i % 2 == 0 ? "560 72" : "44 12")}");
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 330;)
            {
                if (source.TryNext(TimeSpan.FromMilliseconds(40), out var frame) != FrameStatus.Ok)
                {
                    continue;
                }

                var crop = Crop.Of(frame!, area, 0);
                pictures++;
                if (crop.HasInkBesideBackground(BackWindow.Light))
                {
                    outside++;
                    if (outside <= 4 && Pictures.IsOurs(area, back.Handle, island.Handle))
                    {
                        crop.Save(Path.Combine(folder, $"change-{i}-after-{clock.ElapsedMilliseconds}-ms.png"));
                    }
                }
            }

            Thread.Sleep(60);
        }

        report.Check("inside", pictures > 100 && outside == 0, $"content touches the background in {outside} of {pictures} pictures taken during the changes");
        island.Ask("state text");

        // Windows likes to add edges and shadows of its own.
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        var (clean, all) = (0, 0);
        foreach (var size in Sizes)
        {
            island.Ask($"size {size}");
            Thread.Sleep(700);
            var pill = island.Where().Place;
            var around = new RectD(monitor.Bounds.X + (monitor.Bounds.Width / 2) - 500, monitor.Bounds.Y + 4, 1000, 460);
            var shown = Crop.Of(capture.Capture(monitor), around, 0);
            all++;
            if (Math.Abs(shown.NotPlainWidth(BackWindow.Light) - pill.Width) <= 3 && Math.Abs(shown.NotPlainHeight(BackWindow.Light) - pill.Height) <= 3)
            {
                clean++;
            }
            else if (Pictures.IsOurs(around, back.Handle, island.Handle))
            {
                shown.Save(Path.Combine(folder, $"at-rest-{size.Replace(' ', 'x')}.png"));
            }
        }

        report.Check("only-the-pill", clean == all, $"nothing but the pill differs from the plain window behind it for {clean} of {all} shapes");
    }

    private static void SaveEdges(RemoteIsland island, BackWindow.Remote back, MonitorInfo monitor, Report report)
    {
        var folder = Pictures.Folder("edges");
        island.Ask("text The nucleus holds the cell's DNA. केंद्रक में DNA होता है।");
        foreach (var colour in new[] { "light", "dark" })
        {
            back.Ask($"colour {colour}");
            foreach (var size in new[] { "44 12", "440 40" })
            {
                island.Ask($"size {size}");
                Thread.Sleep(900);
                var pill = island.Where().Place;
                var name = Path.Combine(folder, $"{colour}-{size.Replace(' ', 'x')}");
                var saved = Pictures.Save($"{name}.png", back.Handle, island.Handle, monitor, pill, 16, 1)
                    && Pictures.Save($"{name}-end.png", back.Handle, island.Handle, monitor, pill with { Width = 30 * monitor.Scale }, 6, 8);
                report.Check("picture", saved, saved ? $"{name}.png" : "another window was in the way, nothing was saved");
            }
        }

        back.Ask("colour light");
    }
}
