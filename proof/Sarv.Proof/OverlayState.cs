using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sarv.Proof;

/// <summary>Says why ink that should be on the screen is not seen: what Windows knows of our overlays and what lies above them.</summary>
internal static class OverlayState
{
    private const uint Next = 2;

    public static unsafe string Describe()
    {
        var above = new List<string>();
        var found = new List<string>();
        for (var window = GetTopWindow(0); window != 0; window = GetWindow(window, Next))
        {
            if (!IsWindowVisible(window) && ClassOf(window) != "Sarv.Overlay")
            {
                continue;
            }

            GetWindowThreadProcessId(window, out var process);
            if (ClassOf(window) == "Sarv.Overlay" && process == Environment.ProcessId)
            {
                GetWindowDisplayAffinity(window, out var affinity);
                found.Add($"visible {IsWindowVisible(window)}, left out of captures {affinity != 0}, below [{string.Join(", ", above)}]");
            }

            Rect r;
            GetWindowRect(window, &r);
            if (r.Right - r.Left > 1 && r.Bottom - r.Top > 1)
            {
                above.Add($"{ClassOf(window)} of {NameOf(process)} {r.Right - r.Left}x{r.Bottom - r.Top}");
            }
        }

        return found.Count == 0 ? "no overlay" : string.Join("; ", found);
    }

    private static string NameOf(int process)
    {
        try
        {
            using var it = Process.GetProcessById(process);
            return it.ProcessName;
        }
        catch (ArgumentException)
        {
            return "a program that ended";
        }
    }

    private static unsafe string ClassOf(nint window)
    {
        var name = stackalloc char[128];
        return new(name, 0, GetClassName(window, name, 128));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetTopWindow(nint parent);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetWindow(nint window, uint which);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern unsafe bool GetWindowRect(nint window, Rect* bounds);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", ExactSpelling = true)]
    private static extern unsafe int GetClassName(nint window, char* name, int length);
}
