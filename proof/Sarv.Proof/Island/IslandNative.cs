using System.Runtime.InteropServices;

namespace Sarv.Proof.Island;

/// <summary>What the island's proof needs from Windows beyond the list the other proofs share.</summary>
internal static class IslandNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct GuiThreadInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretPlace;
    }

    [DllImport("user32.dll")]
    public static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    [DllImport("user32.dll")]
    public static extern nint SetFocus(nint window);

    [DllImport("user32.dll")]
    public static extern bool AllowSetForegroundWindow(int process);

    [DllImport("user32.dll")]
    public static extern bool AttachThreadInput(uint thread, uint to, bool isAttached);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    public static extern bool FlashWindow(nint window, bool isOn);

    [DllImport("user32.dll")]
    public static extern int FillRect(nint dc, in Rect area, nint brush);

    [DllImport("user32.dll")]
    public static extern bool InvalidateRect(nint window, nint area, bool erase);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    public static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    /// <summary>What a window answers when Windows asks whether a click on it should bring it to the front.</summary>
    public static bool StaysBehindWhenClicked(nint under, nint top)
    {
        const uint mouseActivate = 0x21;
        const int onContent = 1, leftDown = 0x201, noActivate = 3;
        return SendMessage(under, mouseActivate, top, onContent | (leftDown << 16)) == noActivate;
    }

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    public static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string? className, string? title);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("kernel32.dll")]
    public static extern bool QueryProcessCycleTime(nint process, out ulong cycles);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(nint window);

    /// <summary>A window of this kind that belongs to this program; 0 when it has none.</summary>
    public static nint WindowOf(int process, string className)
    {
        for (var window = FindWindowEx(0, 0, className, null); window != 0; window = FindWindowEx(0, window, className, null))
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == process)
            {
                return window;
            }
        }

        return 0;
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, System.Text.StringBuilder name, int length);

    /// <summary>Every window of this program that can be seen, and whether pictures of the screen leave it out.</summary>
    public static List<(nint Window, string Class, bool IsLeftOut)> WindowsOf(int process)
    {
        const uint excludedFromCapture = 0x11;
        var found = new List<(nint, string, bool)>();
        for (var window = FindWindowEx(0, 0, null, null); window != 0; window = FindWindowEx(0, window, null, null))
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == process && IsWindowVisible(window) && VisiblePart(window) is { Width: > 1, Height: > 1 })
            {
                var name = new System.Text.StringBuilder(256);
                _ = GetClassName(window, name, name.Capacity);
                found.Add((window, name.ToString(), GetWindowDisplayAffinity(window, out var affinity) && affinity == excludedFromCapture));
            }
        }

        return found;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(nint window, out uint key, out byte opacity, out uint what);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    /// <summary>Whether it has a button in the taskbar. Only for windows that belong to no other.</summary>
    public static bool IsInTaskbar(nint window)
    {
        const int moreStyle = -20;
        const nint toolWindow = 0x80;
        return (GetWindowLongPtr(window, moreStyle) & toolWindow) == 0;
    }

    public static bool StaysOnTop(nint window) => (GetWindowLongPtr(window, -20) & 8) != 0;

    /// <summary>Getting ready, the blackboard's window counts as visible, but is as clear as air.</summary>
    public static bool IsSeeThrough(nint window)
    {
        const uint byOpacity = 2;
        return GetLayeredWindowAttributes(window, out _, out var opacity, out var what) && (what & byOpacity) != 0 && opacity == 0;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int what, out Rect value, int size);

    /// <summary>Without the shadow and the invisible frame; null when there is no such window.</summary>
    public static Sarv.Core.Geometry.RectD? VisiblePart(nint window)
    {
        const int extendedFrameBounds = 9;
        return DwmGetWindowAttribute(window, extendedFrameBounds, out var r, Marshal.SizeOf<Rect>()) == 0
            ? new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)
            : null;
    }

    [DllImport("gdi32.dll")]
    public static extern nint CreateSolidBrush(uint bgr);

    /// <summary>Which window has the keyboard, in the program that is in front.</summary>
    public static nint Focus()
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(0, ref info) ? info.Focus : 0;
    }
}
