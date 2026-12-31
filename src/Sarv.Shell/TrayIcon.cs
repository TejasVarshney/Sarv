using System.Runtime.InteropServices;
using Sarv.Shell.Logic;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Shell;

/// <summary>The icon beside the clock, with Open, Pause and Quit. A click opens too. Belongs to the thread that made it.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint Message = PInvoke.WM_APP + 1;
    private const int OpenItem = 1, PauseItem = 2, QuitItem = 3;

    private readonly WNDPROC _onMessage;
    private readonly HWND _window;
    private readonly uint _taskbarCame;
    private HICON _icon;
    private int _ink;

    public unsafe TrayIcon(int ink)
    {
        _ink = ink;
        _onMessage = OnMessage;
        _taskbarCame = PInvoke.RegisterWindowMessage("TaskbarCreated");
        var name = $"Sarv.Tray.{Environment.ProcessId}";
        var program = new HINSTANCE(PInvoke.GetModuleHandle((string?)null).DangerousGetHandle());
        fixed (char* className = name)
        {
            PInvoke.RegisterClassEx(new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(), lpfnWndProc = _onMessage, hInstance = program, lpszClassName = className,
            });
        }

        // An ordinary window that is never shown: Windows tells only those when the taskbar was started again.
        _window = PInvoke.CreateWindowEx(default, name, "Sarv", default, 0, 0, 0, 0, default, null, null, null);
        Put(NOTIFY_ICON_MESSAGE.NIM_ADD);
    }

    public event Action? OpenWanted;

    /// <summary>The student switched pausing on or off. <see cref="IsPaused"/> has changed already.</summary>
    public event Action? PauseChanged;

    public event Action? QuitWanted;

    public nint Handle => _window;

    public bool IsPaused { get; private set; }

    /// <summary>The colour of the pen, as 0xRRGGBB.</summary>
    public int Ink
    {
        set
        {
            if (value != _ink)
            {
                _ink = value;
                Put(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
            }
        }
    }

    public void Pause(bool paused)
    {
        if (paused != IsPaused)
        {
            IsPaused = paused;
            Put(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
            PauseChanged?.Invoke();
        }
    }

    public void Dispose()
    {
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, Data());
        PInvoke.DestroyWindow(_window);
        PInvoke.DestroyIcon(_icon);
    }

    private NOTIFYICONDATAW Data() => new() { cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(), hWnd = _window, uID = 1 };

    private void Put(NOTIFY_ICON_MESSAGE how)
    {
        var old = _icon;
        var size = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, PInvoke.GetDpiForSystem());
        _icon = SarvIcon.Make(size, _ink, IsPaused);
        var data = Data();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP;
        data.uCallbackMessage = Message;
        data.hIcon = _icon;
        data.szTip = Texts.Get(IsPaused ? Text.TrayPaused : Text.TrayName);
        PInvoke.Shell_NotifyIcon(how, data);
        if (how == NOTIFY_ICON_MESSAGE.NIM_ADD)
        {
            data.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, data);
        }

        PInvoke.DestroyIcon(old);
    }

    private LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message == _taskbarCame)
        {
            Put(NOTIFY_ICON_MESSAGE.NIM_ADD);
        }
        else if (message == Message)
        {
            switch ((uint)(lParam.Value & 0xFFFF))
            {
                case PInvoke.NIN_SELECT:
                case PInvoke.NIN_SELECT | 1: // with the keyboard
                    Safely.Do(() => OpenWanted?.Invoke());
                    break;
                case PInvoke.WM_CONTEXTMENU:
                    Safely.Do(() => ShowMenu((short)(wParam.Value & 0xFFFF), (short)((wParam.Value >> 16) & 0xFFFF)));
                    break;
            }

            return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    private unsafe void ShowMenu(int x, int y)
    {
        var menu = PInvoke.CreatePopupMenu();
        fixed (char* open = Texts.Get(Text.TrayOpen), pause = Texts.Get(Text.TrayPause), quit = Texts.Get(Text.TrayQuit))
        {
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, OpenItem, open);
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING | (IsPaused ? MENU_ITEM_FLAGS.MF_CHECKED : 0), PauseItem, pause);
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default);
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, QuitItem, quit);
        }

        // Without this, and the empty message after it, the menu stays open when the student clicks elsewhere.
        PInvoke.SetForegroundWindow(_window);
        var chosen = PInvoke.TrackPopupMenuEx(menu, (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_NONOTIFY), x, y, _window, null);
        PInvoke.PostMessage(_window, PInvoke.WM_NULL, default, default);
        PInvoke.DestroyMenu(menu);
        switch (chosen.Value)
        {
            case OpenItem:
                OpenWanted?.Invoke();
                break;
            case PauseItem:
                Pause(!IsPaused);
                break;
            case QuitItem:
                QuitWanted?.Invoke();
                break;
        }
    }
}
