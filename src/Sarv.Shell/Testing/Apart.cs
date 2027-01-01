using System.ComponentModel;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Shell.Testing;

/// <summary>
/// Keeps one window of ours beside every monitor and out of the taskbar, whatever it asks for. So its pictures can be
/// taken while the owner works.
/// </summary>
internal sealed class Apart
{
    /// <summary>Between the last monitor and the window.</summary>
    private const int Gap = 400;

    /// <summary>Windows calls it for as long as the window lives, so it must not be collected.</summary>
    private readonly SUBCLASSPROC _onMessage;
    private readonly Pt _place;

    /// <param name="title">Of a window of this thread that is not shown yet.</param>
    public Apart(string title, MonitorInfo apart)
    {
        _place = new(apart.Bounds.X, apart.Bounds.Y);
        _onMessage = OnMessage;
        var found = HWND.Null;
        PInvoke.EnumThreadWindows(PInvoke.GetCurrentThreadId(), (window, _) =>
        {
            Span<char> name = stackalloc char[200];
            found = name[..PInvoke.GetWindowText(window, name)].SequenceEqual(title) ? window : found;
            return found.IsNull;
        }, default);
        if (found.IsNull || PInvoke.IsWindowVisible(found) || !PInvoke.SetWindowSubclass(found, _onMessage, 77, 0))
        {
            throw new InvalidOperationException($"The window '{title}' cannot be kept apart.");
        }
    }

    /// <summary>This monitor, as if it stood to the right of all others.</summary>
    public static MonitorInfo Beside(MonitorInfo monitor) => monitor with
    {
        Bounds = monitor.Bounds with { X = Monitors.All().Max(m => m.Bounds.Right) + Gap }, IsPrimary = false,
    };

    /// <summary>
    /// Makes Windows' functions for it do nothing, in this program only. The board asks for the front and the keyboard as it
    /// does for students, and Windows sometimes agrees; then what the owner types would go to a window nobody sees.
    /// </summary>
    public static unsafe void NeverTakeTheFront()
    {
        // xor eax, eax; ret: "no" to whoever asks.
        ReadOnlySpan<byte> no = [0x31, 0xC0, 0xC3];
        var windows = NativeLibrary.Load("user32.dll");

        // The first focus of a new program brings its window to the front too.
        foreach (var name in new[] { "SetForegroundWindow", "SetActiveWindow", "SetFocus" })
        {
            var function = (void*)NativeLibrary.GetExport(windows, name);
            if (!PInvoke.VirtualProtect(function, (nuint)no.Length, PAGE_PROTECTION_FLAGS.PAGE_EXECUTE_READWRITE, out var before))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The test could take the front from the owner.");
            }

            no.CopyTo(new(function, no.Length));
            PInvoke.VirtualProtect(function, (nuint)no.Length, before, out _);
        }
    }

    private unsafe LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        if (message == PInvoke.WM_WINDOWPOSCHANGING)
        {
            var place = (WINDOWPOS*)lParam.Value;
            (place->x, place->y) = ((int)_place.X, (int)_place.Y);
        }

        var result = PInvoke.DefSubclassProc(window, message, wParam, lParam);
        if (message == PInvoke.WM_STYLECHANGING && (int)(nuint)wParam == (int)WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE)
        {
            var style = (STYLESTRUCT*)lParam.Value;
            style->styleNew = (style->styleNew | (uint)WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) & ~(uint)WINDOW_EX_STYLE.WS_EX_APPWINDOW;
        }

        return result;
    }
}
