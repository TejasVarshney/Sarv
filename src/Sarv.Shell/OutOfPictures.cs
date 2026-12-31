using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Shell;

/// <summary>
/// Keeps every window of the app out of pictures of the screen, for as long as it exists. The picture for the AI is
/// searched for password fields, but not in our own windows, so an API key that is being typed would be sent. Drawings are
/// not touched: they belong to another thread, and students may record them.
/// </summary>
internal static class OutOfPictures
{
    /// <summary>Windows calls it for as long as the app runs, so it must not be collected.</summary>
    private static readonly WINEVENTPROC OnWindow = Came;

    /// <summary>Only for the test modes that take pictures of the windows.</summary>
    public static bool IsOff { get; set; }

    /// <summary>For the lists, hints and menus that open as windows of their own on this thread.</summary>
    public static void WatchThisThread()
    {
        if (!IsOff)
        {
            PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_CREATE, PInvoke.EVENT_OBJECT_SHOW, HMODULE.Null, OnWindow,
                (uint)Environment.ProcessId, PInvoke.GetCurrentThreadId(), PInvoke.WINEVENT_OUTOFCONTEXT);
        }
    }

    /// <summary>Call before the window can be seen for the first time.</summary>
    /// <exception cref="Win32Exception">Windows refused. Then the window must not be shown.</exception>
    public static void Keep(nint window)
    {
        if (!IsOff && !PInvoke.SetWindowDisplayAffinity((HWND)window, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows refused to leave a window out of pictures.");
        }
    }

    private static void Came(HWINEVENTHOOK hook, uint what, HWND window, int part, int child, uint thread, uint time)
    {
        if (what == PInvoke.EVENT_OBJECT_DESTROY || part != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || child != 0
            || PInvoke.GetAncestor(window, GET_ANCESTOR_FLAGS.GA_ROOT) != window)
        {
            return;
        }

        if (!PInvoke.SetWindowDisplayAffinity(window, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE) && PInvoke.IsWindowVisible(window))
        {
            Trace.TraceWarning("A small window could not be left out of pictures.");
        }
    }
}
