using Sarv.Core.Geometry;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Shell.Island;

/// <summary>What the island has to know about the desktop. Checks replace it, so that nothing depends on the pointer.</summary>
internal interface IDesktop
{
    IReadOnlyList<MonitorInfo> Monitors();

    MonitorInfo? MonitorAtPointer();

    /// <summary>The window the student works in; null for the desktop itself and for our own.</summary>
    (RectD Bounds, bool HasTitle)? FrontWindow();
}

internal sealed class RealDesktop : IDesktop
{
    public IReadOnlyList<MonitorInfo> Monitors() => Sarv.Windows.Monitors.All();

    public MonitorInfo? MonitorAtPointer()
    {
        try
        {
            return Sarv.Windows.Monitors.AtPointer();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Windows' sign-in screen is in front, or the monitor was just unplugged.
            return null;
        }
    }

    public unsafe (RectD Bounds, bool HasTitle)? FrontWindow()
    {
        var front = PInvoke.GetForegroundWindow();
        uint process;
        if (front.IsNull || PInvoke.GetWindowThreadProcessId(front, &process) == 0 || process == Environment.ProcessId
            || front == PInvoke.GetShellWindow() || !PInvoke.GetWindowRect(front, out var r))
        {
            return null;
        }

        // The desktop picture lies in a window of this kind, which covers the screen and can be in front.
        Span<char> name = stackalloc char[64];
        var length = PInvoke.GetClassName(front, name);
        if (name[..length] is "WorkerW" or "Progman")
        {
            return null;
        }

        var style = (WINDOW_STYLE)(uint)PInvoke.GetWindowLongPtr(front, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        return (new(r.left, r.top, r.right - r.left, r.bottom - r.top), (style & WINDOW_STYLE.WS_CAPTION) == WINDOW_STYLE.WS_CAPTION);
    }
}
