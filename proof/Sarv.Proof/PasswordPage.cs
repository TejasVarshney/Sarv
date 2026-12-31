using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof;

/// <summary>
/// A page over the whole screen, still or moving, with a real password box that holds made-up words. Like the other test
/// windows it runs in a process of its own, says where the box is, and closes when its input does.
/// </summary>
internal static class PasswordPage
{
    private const int CellSize = 40;
    private static readonly WNDPROC WindowProcedure = OnMessage;

    public sealed class Remote : IDisposable
    {
        private readonly Process _process;

        public Remote(bool moving)
        {
            _process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["password-page", moving ? "moving" : "still"])
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            })!;
            var place = _process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult()!
                .Split(' ').Select(long.Parse).ToArray();
            (Handle, Box) = (place[0], new(place[1], place[2], place[3], place[4]));
        }

        public long Handle { get; }

        /// <summary>In screen pixels.</summary>
        public RectD Box { get; }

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

    public static unsafe int Run(bool moving)
    {
        var screen = Sarv.Windows.Monitors.All().Single(m => m.IsPrimary).Bounds;
        HWND window;
        fixed (char* name = "Sarv.PasswordPage")
        {
            PInvoke.RegisterClassEx(new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = WindowProcedure,
                hInstance = new HINSTANCE(PInvoke.GetModuleHandle((string?)null).DangerousGetHandle()),
                lpszClassName = name,
            });
            window = PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOPMOST, "Sarv.PasswordPage", "Sarv test page", WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_CLIPCHILDREN,
                (int)screen.X, (int)screen.Y, (int)screen.Width, (int)screen.Height, default, null, null, null);
        }

        const uint isPassword = 0x20;
        var box = PInvoke.CreateWindowEx(default, "Edit", "made up words", WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_BORDER | (WINDOW_STYLE)isPassword,
            600, 300, 420, 48, window, null, null, null);
        PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(window);
        PInvoke.GetWindowRect(box, out var place);

        // Painting has a thread of its own, so that the window answers other programs as quickly as a normal one.
        var finished = false;
        var painting = new Thread(() =>
        {
            var clock = Stopwatch.StartNew();
            var width = ((int)screen.Width / CellSize) + 1;
            var pixels = new uint[width * (((int)screen.Height / CellSize) + 1)];
            for (var frames = 0; !Volatile.Read(ref finished); frames++)
            {
                if (moving || frames == 0)
                {
                    Paint(window, pixels, width, clock.Elapsed.TotalSeconds);
                }

                PInvoke.DwmFlush();
                if (frames == 10)
                {
                    Console.WriteLine($"{(nint)window} {place.left} {place.top} {place.right - place.left} {place.bottom - place.top}");
                }
            }
        });
        painting.Start();
        new Thread(() =>
        {
            while (Console.ReadLine() is not null)
            {
            }

            Volatile.Write(ref finished, true);
            painting.Join();
            Environment.Exit(0);
        }) { IsBackground = true }.Start();

        while (true)
        {
            if (PInvoke.PeekMessage(out var message, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                PInvoke.TranslateMessage(message);
                PInvoke.DispatchMessage(message);
            }
            else
            {
                WaitMessage();
            }
        }
    }

    /// <summary>Green and blue squares, never black and never the colour of ink.</summary>
    private static unsafe void Paint(HWND window, uint[] pixels, int width, double seconds)
    {
        var height = pixels.Length / width;
        for (var i = 0; i < pixels.Length; i++)
        {
            var wave = Math.Sin((i % width * 0.5) + (i / width * 0.4) + (seconds * 5));
            pixels[i] = ((uint)(150 + (80 * wave)) << 8) | (uint)(150 - (80 * wave));
        }

        var info = new BITMAPINFO();
        info.bmiHeader = new() { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 };
        var dc = PInvoke.GetDC(window);
        PInvoke.SetStretchBltMode(dc, STRETCH_BLT_MODE.COLORONCOLOR);
        fixed (uint* data = pixels)
        {
            PInvoke.StretchDIBits(dc, 0, 0, width * CellSize, height * CellSize, 0, 0, width, height, data, &info, DIB_USAGE.DIB_RGB_COLORS, ROP_CODE.SRCCOPY);
        }

        PInvoke.ReleaseDC(window, dc);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WaitMessage();

    private static LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_ERASEBKGND:
                return new LRESULT(1);
            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return default;
            default:
                return PInvoke.DefWindowProc(window, message, wParam, lParam);
        }
    }
}
