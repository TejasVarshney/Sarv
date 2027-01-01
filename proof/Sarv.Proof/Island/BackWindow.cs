using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof.Island;

/// <summary>
/// The student's window, as far as the island can tell: maximised, up to the very top like a browser with its tabs,
/// in one plain colour, with a text box that has the keyboard. It counts every sign of losing the front, also ones too
/// short to see from outside. It runs in its own process and closes when its input closes.
/// </summary>
internal static class BackWindow
{
    public const uint Light = 0xF4F4F4;
    public const uint Dark = 0x1E1E1E;

    private const string ClassName = "Sarv.BackWindow";
    private const uint WmNcCalcSize = 0x83, WmNcActivate = 0x86, WmActivate = 0x06, WmSetFocus = 0x07, WmCommand = 0x111;
    private const uint EditLostFocus = 0x200;
    private static readonly WNDPROC WindowProcedure = OnMessage;
    private static readonly ConcurrentQueue<string> Orders = [];
    private static uint _colour = Light;
    private static nint _edit;
    private static int _losses;
    private static string _taker = "nobody";

    public sealed class Remote : IDisposable
    {
        private readonly Process _process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["island-back"])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false,
        })!;

        public Remote()
        {
            var words = Answer().Split(' ');
            (Handle, Edit) = (nint.Parse(words[0]), nint.Parse(words[1]));
        }

        public nint Handle { get; }

        public nint Edit { get; }

        /// <summary>How often it stopped being in front, or its text box lost the keyboard.</summary>
        public int Losses => int.Parse(Ask("losses"));

        public string Ask(string order)
        {
            _process.StandardInput.WriteLine(order);
            return Answer();
        }

        private string Answer()
        {
            var line = _process.StandardOutput.ReadLineAsync();
            return line.Wait(10_000) && line.Result is { } text ? text : throw new InvalidOperationException("The window behind does not answer.");
        }

        public void Dispose()
        {
            _process.StandardInput.Close();
            if (!_process.WaitForExit(3000))
            {
                _process.Kill();
            }

            _process.Dispose();
        }
    }

    public static unsafe int Run()
    {
        HWND window;
        fixed (char* name = ClassName)
        {
            PInvoke.RegisterClassEx(new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = WindowProcedure,
                hInstance = new HINSTANCE(PInvoke.GetModuleHandle((string?)null).DangerousGetHandle()),
                lpszClassName = name,
            });
        }

        window = PInvoke.CreateWindowEx(default, ClassName, "Sarv test window", WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_CLIPCHILDREN,
            100, 100, 1200, 800, default, null, null, null);
        _edit = PInvoke.CreateWindowEx(default, "EDIT", "", WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_BORDER,
            200, 700, 600, 40, window, null, null, null);
        PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED);
        PInvoke.SetForegroundWindow(window);
        TestWindow.PutAbove(window);
        Console.WriteLine($"{(nint)window} {_edit}");

        var finished = false;
        new Thread(() =>
        {
            while (Console.ReadLine() is { } line)
            {
                Orders.Enqueue(line);
            }

            Volatile.Write(ref finished, true);
        }) { IsBackground = true }.Start();

        while (!Volatile.Read(ref finished))
        {
            while (PInvoke.PeekMessage(out var message, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                PInvoke.TranslateMessage(message);
                PInvoke.DispatchMessage(message);
            }

            while (Orders.TryDequeue(out var order))
            {
                Console.WriteLine(Obey(window, order.Split(' ')));
            }

            if (PInvoke.GetForegroundWindow() is var front && front != window)
            {
                _taker = Describe(front);
            }

            Thread.Sleep(2);
        }

        return 0;
    }

    /// <summary>Its program and kind. Not its title, which can say what the owner is doing.</summary>
    internal static string Describe(HWND window)
    {
        IslandNative.GetWindowThreadProcessId(window, out var process);
        try
        {
            return process == 0 ? "no window at all" : $"{Process.GetProcessById((int)process).ProcessName} {process}{(PInvoke.IsWindowVisible(window) ? "" : ", hidden")}";
        }
        catch (ArgumentException)
        {
            return $"program {process}, which has ended";
        }
    }

    private static string Obey(HWND window, string[] order)
    {
        switch (order)
        {
            case ["losses"]:
                return $"{_losses}";
            case ["taker"]:
                return _taker;
            case ["colour", var name]:
                _colour = name == "light" ? Light : Dark;
                IslandNative.InvalidateRect(window, 0, true);
                break;
            case ["front"]:
                PInvoke.BringWindowToTop(window);
                PInvoke.SetForegroundWindow(window);
                break;
            case ["fullscreen"]:
                // As browsers do it for a video: no frame at all, and as large as the monitor.
                var all = Sarv.Windows.Monitors.All().Single(m => m.IsPrimary).Bounds;
                IslandNative.SetWindowLongPtr(window, -16, unchecked((nint)(uint)(WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_CLIPCHILDREN)));
                IslandNative.SetWindowPos(window, 0, (int)all.X, (int)all.Y, (int)all.Width, (int)all.Height, 0x20);
                break;
            case ["windowed"]:
                IslandNative.SetWindowLongPtr(window, -16, (nint)(uint)(WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_CLIPCHILDREN));
                PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
                PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED);
                break;
            case ["allow", var process]:
                return IslandNative.AllowSetForegroundWindow(int.Parse(process)) ? "yes" : "no";
            case ["take-front"]:
                // Only for checks that run while nobody is at the PC: it takes the keyboard from whoever has it.
                var (ours, theirs) = (IslandNative.GetCurrentThreadId(), IslandNative.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), out _));
                var isAttached = theirs != 0 && theirs != ours && IslandNative.AttachThreadInput(ours, theirs, true);
                PInvoke.SetForegroundWindow(window);
                PInvoke.BringWindowToTop(window);
                if (isAttached)
                {
                    IslandNative.AttachThreadInput(ours, theirs, false);
                }

                // Windows refused it the front when it began, and since then its button in the taskbar asks for attention.
                IslandNative.FlashWindow(window, false);
                IslandNative.SetFocus(_edit);
                return PInvoke.GetForegroundWindow() == window ? "yes" : "no";
        }

        return "done";
    }

    private static unsafe LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case WmNcCalcSize when wParam != 0:
                return default; // no title bar of its own, like a browser
            case WmNcActivate when wParam == 0:
            case WmActivate when (wParam & 0xFFFF) == 0:
            case WmCommand when (nint)lParam.Value == _edit && ((uint)wParam >> 16) == EditLostFocus:
                _losses++;
                break;
            case WmSetFocus:
                IslandNative.SetFocus(_edit);
                return default;
            case PInvoke.WM_ERASEBKGND:
                PInvoke.GetClientRect(window, out var client);
                var brush = IslandNative.CreateSolidBrush(_colour);
                IslandNative.FillRect((nint)(nuint)wParam, new() { Right = client.right, Bottom = client.bottom }, brush);
                PInvoke.DeleteObject((HGDIOBJ)brush);
                return new LRESULT(1);
            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }
}
