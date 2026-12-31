using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace Sarv.Windows;

public static class Monitors
{
    private const uint PrimaryFlag = 1;

    public static IReadOnlyList<MonitorInfo> All() =>
        InPhysicalPixels(() => Handles().Select(Describe).OfType<MonitorInfo>().ToList());

    public static MonitorInfo AtPointer() => InPhysicalPixels(() =>
    {
        if (!PInvoke.GetCursorPos(out Point pointer))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows did not report where the pointer is.");
        }

        return Describe(PInvoke.MonitorFromPoint(pointer, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST))
            ?? throw new InvalidOperationException("The monitor under the pointer was just disconnected.");
    });

    /// <summary>Windows' handle for the monitor, or null when it is not connected.</summary>
    internal static nint? HandleOf(string deviceName) => InPhysicalPixels<nint?>(() =>
    {
        foreach (var handle in Handles())
        {
            if (Describe(handle)?.DeviceName == deviceName)
            {
                return handle;
            }
        }

        return null;
    });

    private static unsafe List<HMONITOR> Handles()
    {
        var handles = new List<HMONITOR>();
        PInvoke.EnumDisplayMonitors(default, (RECT*)null, (monitor, _, _, _) =>
        {
            handles.Add(monitor);
            return true;
        }, default);
        return handles;
    }

    /// <summary>Null when the monitor was disconnected between being listed and being asked about.</summary>
    private static unsafe MonitorInfo? Describe(HMONITOR monitor)
    {
        var info = new MONITORINFOEXW();
        info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info)
            || PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpi, out _).Failed)
        {
            return null;
        }

        var r = info.monitorInfo.rcMonitor;
        return new(
            info.szDevice.ToString(),
            new(r.left, r.top, r.right - r.left, r.bottom - r.top),
            dpi / 96.0,
            (info.monitorInfo.dwFlags & PrimaryFlag) != 0);
    }

    /// <summary>Windows reports scaled-down numbers to threads that have not said they handle scaling.</summary>
    internal static T InPhysicalPixels<T>(Func<T> read)
    {
        var before = PInvoke.SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        try
        {
            return read();
        }
        finally
        {
            PInvoke.SetThreadDpiAwarenessContext(before);
        }
    }
}
