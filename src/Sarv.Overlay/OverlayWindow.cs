using System.ComponentModel;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Windows;
using SharpGen.Runtime;
using Vortice.Direct2D1;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Overlay;

/// <summary>
/// A see-through window covering one monitor: always on top, never focused and always click-through.
/// It has its own thread for Windows' messages, so any thread may use it. Drawing units are physical
/// pixels, with (0, 0) at the monitor's top left corner.
/// </summary>
public sealed class OverlayWindow : ICaptureExcludable, IDisposable
{
    private const string ClassName = "Sarv.Overlay";
    private const int DeviceRemoved = unchecked((int)0x887A0005);
    private const int DeviceHung = unchecked((int)0x887A0006);
    private const int DeviceReset = unchecked((int)0x887A0007);
    private const int RecreateTarget = unchecked((int)0x8899000C);

    private static readonly WNDPROC WindowProcedure = OnMessage;
    private static readonly Dictionary<nint, OverlayWindow> Windows = [];
    private static readonly Lazy<ushort> WindowClass = new(RegisterWindowClass);

    private readonly object _drawing = new();
    private readonly Thread _thread;
    private volatile MonitorInfo _monitor;
    private MonitorInfo? _surfaceMonitor;
    private OverlaySurface? _surface;
    private bool _disposed;

    public OverlayWindow(MonitorInfo monitor)
    {
        _monitor = monitor;
        var created = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() => Run(created)) { IsBackground = true, Name = "Sarv overlay" };
        _thread.Start();
        Handle = created.Task.GetAwaiter().GetResult();
    }

    /// <summary>Raised when the monitor's size, position or scaling changed. Draw again; this comes on another thread.</summary>
    public event Action? MonitorChanged;

    public nint Handle { get; }

    /// <summary>The monitor as it is now, which can differ from the one given at the start.</summary>
    public MonitorInfo Monitor => _monitor;

    public void Show() => PInvoke.ShowWindow((HWND)Handle, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

    public void Hide() => PInvoke.ShowWindow((HWND)Handle, SHOW_WINDOW_CMD.SW_HIDE);

    /// <summary>
    /// Clears to transparent, draws and shows the result on the next screen refresh. Nothing is redrawn until
    /// the next call. The context is replaced when the display changes, so do not keep things made from it
    /// for use with a different context.
    /// </summary>
    public void Render(Action<ID2D1DeviceContext> draw)
    {
        lock (_drawing)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                Surface().Draw(draw);
            }
            catch (SharpGenException e) when (e.HResult is DeviceRemoved or DeviceHung or DeviceReset or RecreateTarget)
            {
                DropSurface();
                Surface().Draw(draw);
            }
        }
    }

    /// <summary>Leaves the drawings out of every screen capture, or puts them back.</summary>
    public void SetExcludedFromCapture(bool excluded)
    {
        var affinity = excluded ? WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE : WINDOW_DISPLAY_AFFINITY.WDA_NONE;
        if (!PInvoke.SetWindowDisplayAffinity((HWND)Handle, affinity))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows refused to change whether drawings are captured.");
        }
    }

    public void Dispose()
    {
        lock (_drawing)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DropSurface();
        }

        // Only the thread that made a window may destroy it.
        PInvoke.PostMessage((HWND)Handle, PInvoke.WM_CLOSE, default, default);
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join();
        }
    }

    private OverlaySurface Surface()
    {
        var monitor = _monitor;
        if (_surface is null || _surfaceMonitor?.Bounds != monitor.Bounds)
        {
            DropSurface();
            _surface = new OverlaySurface(Handle, monitor.DeviceName, (int)monitor.Bounds.Width, (int)monitor.Bounds.Height);
            _surfaceMonitor = monitor;
        }

        return _surface;
    }

    private void DropSurface()
    {
        _surface?.Dispose();
        _surface = null;
    }

    private void Run(TaskCompletionSource<nint> created)
    {
        HWND window;
        try
        {
            PInvoke.SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            window = Create(_monitor.Bounds);
            lock (Windows)
            {
                Windows[window] = this;
            }
        }
        catch (Exception e)
        {
            created.SetException(e);
            return;
        }

        created.SetResult(window);
        while (PInvoke.GetMessage(out var message, default, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(message);
            PInvoke.DispatchMessage(message);
        }

        lock (Windows)
        {
            Windows.Remove(window);
        }
    }

    private static unsafe HWND Create(RectD bounds)
    {
        _ = WindowClass.Value;
        var window = PInvoke.CreateWindowEx(
            WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP | WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT
                | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            ClassName, "Sarv drawings", WINDOW_STYLE.WS_POPUP,
            (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height,
            default, null, null, null);
        if (window.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not create the drawing window.");
        }

        // Without this, Windows takes the overlay for a full-screen app and holds back the student's notifications.
        fixed (char* notFullScreen = "NonRudeHWND")
        {
            PInvoke.SetProp(window, notFullScreen, new HANDLE(1));
        }

        PInvoke.SetLayeredWindowAttributes(window, default, 255, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        return window;
    }

    private static unsafe ushort RegisterWindowClass()
    {
        fixed (char* name = ClassName)
        {
            var description = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = WindowProcedure,
                hInstance = new HINSTANCE(PInvoke.GetModuleHandle((string?)null).DangerousGetHandle()),
                lpszClassName = name,
            };
            var atom = PInvoke.RegisterClassEx(description);
            return atom != 0 ? atom : throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    private static LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_MOUSEACTIVATE:
                return new LRESULT((nint)PInvoke.MA_NOACTIVATE);
            case PInvoke.WM_DPICHANGED:
            case PInvoke.WM_DISPLAYCHANGE:
                // Windows suggests a scaled rectangle here; the overlay must keep covering the whole monitor instead.
                Find(window)?.FollowMonitor();
                return default;
            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return default;
            default:
                return PInvoke.DefWindowProc(window, message, wParam, lParam);
        }
    }

    private static OverlayWindow? Find(nint window)
    {
        lock (Windows)
        {
            return Windows.GetValueOrDefault(window);
        }
    }

    private void FollowMonitor()
    {
        var now = Monitors.All().FirstOrDefault(m => m.DeviceName == _monitor.DeviceName);
        if (now is null)
        {
            return;
        }

        _monitor = now;
        PInvoke.SetWindowPos((HWND)Handle, HWND.HWND_TOPMOST,
            (int)now.Bounds.X, (int)now.Bounds.Y, (int)now.Bounds.Width, (int)now.Bounds.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        MonitorChanged?.Invoke();
    }
}
