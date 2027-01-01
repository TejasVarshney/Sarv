using System.Drawing;
using Sarv.Core.Geometry;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof.Island;

/// <summary>Saves pictures of our own windows, and only when nothing of the owner's screen can be in them.</summary>
internal static class Pictures
{
    /// <summary>An empty folder beside the build output, which git ignores.</summary>
    public static string Folder(string name, string old = "*.png")
    {
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "pictures", name));
        Directory.CreateDirectory(folder);
        foreach (var file in Directory.GetFiles(folder, old))
        {
            File.Delete(file);
        }

        return folder;
    }

    /// <returns>False when a window that is not ours is in the way. Nothing is saved then.</returns>
    public static bool Save(string path, nint back, nint island, MonitorInfo monitor, RectD area, int more, int enlarged)
    {
        // A new source each time, so that the picture is one of the screen as it is now.
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        if (Take(capture, back, island, monitor, area, more) is not { } crop)
        {
            return false;
        }

        crop.Enlarged(enlarged).Save(path);
        return true;
    }

    /// <summary>
    /// A window with a frame. Windows counts some pixels round it as part of it through which one sees what is behind,
    /// so only the visible part is taken, and what lies round that has to be ours as well.
    /// </summary>
    public static bool SaveWindow(string path, nint back, nint window, MonitorInfo monitor)
    {
        const int invisibleFrame = 16;
        if (IslandNative.VisiblePart(window) is not { } seen)
        {
            return false;
        }

        var around = new RectD(seen.X - invisibleFrame, seen.Y - invisibleFrame, seen.Width + (2 * invisibleFrame), seen.Height + (2 * invisibleFrame));
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        if (!IsInFront() || Take(capture, back, window, monitor, seen, 0) is not { } crop || !IsInFront())
        {
            return false;
        }

        crop.Save(path);
        return true;

        // The window behind is ours as well, but a picture of it is no picture of this window.
        bool IsInFront() => IsOurs(seen, window, window) && IsOurs(around, back, window);
    }

    /// <returns>Null when a window that is not ours is in the way.</returns>
    public static Crop? Take(ScreenCapture capture, nint back, nint island, MonitorInfo monitor, RectD area, int more)
    {
        var place = new RectD(area.X - more, area.Y - more, area.Width + (2 * more), area.Height + (2 * more));
        if (!IsOurs(place, back, island))
        {
            return null;
        }

        var crop = Crop.Of(capture.Capture(monitor), area, more);
        return IsOurs(place, back, island) ? crop : null;
    }

    /// <summary>The program and the kind of window that covers ours here. Not its title, which can say what the owner is doing.</summary>
    public static string InTheWay(RectD place, nint ours)
    {
        for (var y = place.Y; y < place.Bottom; y += 6)
        {
            for (var x = place.X; x < place.Right; x += 6)
            {
                var root = (nint)PInvoke.GetAncestor(PInvoke.WindowFromPoint(new Point((int)x, (int)y)), GET_ANCESTOR_FLAGS.GA_ROOT);
                if (root != ours)
                {
                    return $"{IslandNative.Describe(root)} at {x:F0}, {y:F0}";
                }
            }
        }

        return "nothing any more";
    }

    public static bool IsOurs(RectD place, nint back, nint island)
    {
        for (var y = place.Y; y < place.Bottom; y += 6)
        {
            for (var x = place.X; x < place.Right; x += 6)
            {
                var root = (nint)PInvoke.GetAncestor(PInvoke.WindowFromPoint(new Point((int)Math.Max(x, 0), (int)Math.Max(y, 0))), GET_ANCESTOR_FLAGS.GA_ROOT);
                if (root != back && root != island)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
