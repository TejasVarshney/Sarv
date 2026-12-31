using System.ComponentModel;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Windows;
using SharpGen.Runtime;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Overlay;

/// <summary>
/// The button with which the student removes everything drawn. Show it while there are drawings. The drawing window
/// lets every click through, so this is a small window of its own, at the top centre of the monitor. It never takes
/// the keyboard from the student's app, and is never in a screen capture. Any thread may use it.
/// </summary>
public sealed class ClearButton : IDisposable
{
    private const string ClassName = "Sarv.ClearButton";
    private const string Label = "\u2715  Clear";

    // At 100% scaling.
    private const int Width = 104;
    private const int Height = 36;
    private const int FromTop = 12;
    private const int TextSize = 15;

    private const uint ShowMessage = PInvoke.WM_APP + 1;
    private const uint HideMessage = PInvoke.WM_APP + 2;

    private static readonly WNDPROC WindowProcedure = OnMessage;
    private static readonly Dictionary<nint, ClearButton> Buttons = [];
    private static readonly Lazy<ushort> WindowClass = new(RegisterWindowClass);

    // Everything below belongs to the button's own thread.
    private readonly Thread _thread;
    private MonitorInfo _monitor;
    private OverlaySurface? _surface;
    private bool _shown;
    private bool _pointed;
    private bool _pressed;

    public ClearButton(MonitorInfo monitor)
    {
        _monitor = monitor;
        var created = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() => Run(created)) { IsBackground = true, Name = "Sarv clear button" };
        _thread.Start();
        Handle = created.Task.GetAwaiter().GetResult();
    }

    /// <summary>The student wants all drawings gone. This comes on the button's own thread.</summary>
    public event Action? Clicked;

    public nint Handle { get; private set; }

    public void Show() => PInvoke.PostMessage((HWND)Handle, ShowMessage, default, default);

    public void Hide() => PInvoke.PostMessage((HWND)Handle, HideMessage, default, default);

    public void Dispose()
    {
        // Only the thread that made a window may destroy it. After that this message goes nowhere.
        PInvoke.PostMessage((HWND)Handle, PInvoke.WM_CLOSE, default, default);
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join();
        }
    }

    private static RectD PlaceOn(MonitorInfo m)
    {
        var (width, height) = (Math.Round(Width * m.Scale), Math.Round(Height * m.Scale));
        return new(Math.Round(m.Bounds.X + ((m.Bounds.Width - width) / 2)), Math.Round(m.Bounds.Y + (FromTop * m.Scale)), width, height);
    }

    private void Run(TaskCompletionSource<nint> created)
    {
        HWND window;
        try
        {
            PInvoke.SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            window = Create(PlaceOn(_monitor));
            Handle = window;
            lock (Buttons)
            {
                Buttons[window] = this;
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

        lock (Buttons)
        {
            Buttons.Remove(window);
        }

        _surface?.Dispose();
    }

    private static unsafe HWND Create(RectD place)
    {
        _ = WindowClass.Value;
        var window = PInvoke.CreateWindowEx(
            WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP | WINDOW_EX_STYLE.WS_EX_TOPMOST
                | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            ClassName, "Clear all drawings", WINDOW_STYLE.WS_POPUP,
            (int)place.X, (int)place.Y, (int)place.Width, (int)place.Height,
            default, null, null, null);
        if (window.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not create the clear button.");
        }

        if (!PInvoke.SetWindowDisplayAffinity(window, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE))
        {
            var error = Marshal.GetLastPInvokeError();
            PInvoke.DestroyWindow(window);
            throw new Win32Exception(error, "Windows refused to leave the clear button out of captures.");
        }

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
                hCursor = PInvoke.LoadCursor(default, PInvoke.IDC_HAND),
                lpszClassName = name,
            };
            var atom = PInvoke.RegisterClassEx(description);
            return atom != 0 ? atom : throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    private static LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        ClearButton? button;
        lock (Buttons)
        {
            button = Buttons.GetValueOrDefault(window);
        }

        if (message == PInvoke.WM_DESTROY)
        {
            PInvoke.PostQuitMessage(0);
            return default;
        }

        return button?.Handled(message, lParam) ?? PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    /// <summary>What to answer, or null to leave the message to Windows.</summary>
    private LRESULT? Handled(uint message, LPARAM lParam)
    {
        switch (message)
        {
            case ShowMessage:
                _shown = true;
                Place(SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
                return default(LRESULT);
            case HideMessage:
                (_shown, _pointed, _pressed) = (false, false, false);
                PInvoke.ShowWindow((HWND)Handle, SHOW_WINDOW_CMD.SW_HIDE);
                return default(LRESULT);
            case PInvoke.WM_MOUSEACTIVATE:
                return new LRESULT((nint)PInvoke.MA_NOACTIVATE);
            case PInvoke.WM_MOUSEMOVE:
                if (!_pointed)
                {
                    _pointed = true;
                    TellWhenPointerLeaves();
                    Draw();
                }

                return default(LRESULT);
            case PInvoke.WM_MOUSELEAVE:
                _pointed = false;
                Draw();
                return default(LRESULT);
            case PInvoke.WM_LBUTTONDOWN:
                _pressed = true;
                PInvoke.SetCapture((HWND)Handle);
                Draw();
                return default(LRESULT);
            case PInvoke.WM_LBUTTONUP:
                var clicked = _pressed && IsInside(lParam);
                _pressed = false;
                PInvoke.ReleaseCapture();
                Draw();
                if (clicked)
                {
                    Clicked?.Invoke();
                }

                return default(LRESULT);
            case PInvoke.WM_DPICHANGED:
            case PInvoke.WM_DISPLAYCHANGE:
                _monitor = Monitors.All().FirstOrDefault(m => m.DeviceName == _monitor.DeviceName) ?? _monitor;
                _surface?.Dispose();
                _surface = null;
                Place(default);
                return default(LRESULT);
            default:
                return null;
        }
    }

    private void Place(SET_WINDOW_POS_FLAGS more)
    {
        Draw();
        var place = PlaceOn(_monitor);
        PInvoke.SetWindowPos((HWND)Handle, HWND.HWND_TOPMOST,
            (int)place.X, (int)place.Y, (int)place.Width, (int)place.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | more);
    }

    private bool IsInside(LPARAM where)
    {
        // Two signed 16-bit numbers. They are negative when the pointer is above or to the left.
        var (x, y) = ((short)(where.Value & 0xFFFF), (short)((where.Value >> 16) & 0xFFFF));
        var place = PlaceOn(_monitor);
        return new RectD(0, 0, place.Width, place.Height).Contains(new(x, y));
    }

    private unsafe void TellWhenPointerLeaves()
    {
        var track = new TRACKMOUSEEVENT
        {
            cbSize = (uint)sizeof(TRACKMOUSEEVENT),
            dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
            hwndTrack = (HWND)Handle,
        };
        PInvoke.TrackMouseEvent(ref track);
    }

    private void Draw()
    {
        if (!_shown)
        {
            return;
        }

        try
        {
            Surface().Draw(Paint);
        }
        catch (SharpGenException)
        {
            // The graphics card was reset. One new try; if that fails too, the button still works, only unpainted.
            _surface?.Dispose();
            _surface = null;
            try
            {
                Surface().Draw(Paint);
            }
            catch (SharpGenException)
            {
                _surface?.Dispose();
                _surface = null;
            }
        }
    }

    private OverlaySurface Surface()
    {
        var place = PlaceOn(_monitor);
        return _surface ??= new OverlaySurface(Handle, _monitor.DeviceName, (int)place.Width, (int)place.Height);
    }

    private void Paint(ID2D1DeviceContext context)
    {
        var (place, scale) = (PlaceOn(_monitor), (float)_monitor.Scale);
        var (width, height) = ((float)place.Width, (float)place.Height);
        var shade = _pressed ? 0.08f : _pointed ? 0.30f : 0.16f;
        using var back = context.CreateSolidColorBrush(new Color4(shade, shade, shade + 0.02f, 0.96f));
        using var edge = context.CreateSolidColorBrush(new Color4(1, 1, 1, 0.25f));
        using var white = context.CreateSolidColorBrush(new Color4(1, 1, 1, 1));
        var shape = new RoundedRectangle(new System.Drawing.RectangleF(0.5f, 0.5f, width - 1, height - 1), height / 2, height / 2);
        context.FillRoundedRectangle(shape, back);
        context.DrawRoundedRectangle(shape, edge, 1);

        using var writing = DWrite.DWriteCreateFactory<IDWriteFactory>();
        using var format = writing.CreateTextFormat("Segoe UI", null!, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, TextSize * scale, "en-us");
        format.TextAlignment = TextAlignment.Center;
        format.ParagraphAlignment = ParagraphAlignment.Center;
        context.DrawText(Label, format, new Rect(0, 0, width, height), white);
    }
}
