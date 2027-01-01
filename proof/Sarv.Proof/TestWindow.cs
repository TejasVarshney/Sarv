using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof;

internal enum TestPicture
{
    /// <summary>A green and blue pattern that changes on every frame, like a video.</summary>
    Changing,

    /// <summary>Plain grey.</summary>
    Grey,

    /// <summary>A long page of text that scrolls itself and reports where and when it stopped.</summary>
    Page,

    /// <summary>The plant cell, over the whole screen including the taskbar.</summary>
    PlantCell,
}

/// <summary>
/// A maximised window to draw over. It runs in its own process, because Windows treats clicks through to the
/// same process differently. It closes when its input closes, so it never outlives the proof.
/// </summary>
internal static class TestWindow
{
    private const int PictureWidth = 480;
    private const int PictureHeight = 300;
    private static readonly WNDPROC WindowProcedure = OnMessage;

    /// <summary>A test window started in another process, and the way to talk to it.</summary>
    public sealed class Remote : IDisposable
    {
        private readonly Process _process;
        private readonly BlockingCollection<string> _replies = [];
        private readonly ConcurrentQueue<(int Position, TimeSpan At)> _stops = [];

        public Remote(TestPicture picture)
        {
            _process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["test-window", picture.ToString()])
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            })!;
            _process.OutputDataReceived += (_, line) => OnLine(line.Data);
            _process.BeginOutputReadLine();
            Handle = nint.Parse(Reply());
        }

        /// <summary>Where the page came to rest so far, and when, on the clock of <see cref="Stopwatch"/>.</summary>
        public IReadOnlyCollection<(int Position, TimeSpan At)> Stops => _stops;

        public nint Handle { get; }

        public void BringToFront()
        {
            _process.StandardInput.WriteLine("front");
            Reply();
        }

        private string Reply() => _replies.TryTake(out var line, 10_000)
            ? line
            : throw new InvalidOperationException("The test window does not answer.");

        private void OnLine(string? line)
        {
            if (line?.Split(' ') is ["stop", var position, var ticks])
            {
                _stops.Enqueue((int.Parse(position), new TimeSpan(long.Parse(ticks))));
            }
            else if (line is not null)
            {
                _replies.Add(line);
            }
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

    /// <summary>
    /// Over all ordinary windows, but not over those that always stay on top. Windows does not give the front to a program
    /// that the owner did not start, so asking for it is not enough while another program has it.
    /// </summary>
    internal static void PutAbove(nint window)
    {
        const uint noSizeNoMoveNoActivate = 0x1 | 0x2 | 0x10;
        const nint topmost = -1, notTopmost = -2;

        // Newer versions of Windows 11 do nothing at the first wish to be on top.
        SetWindowPos(window, notTopmost, 0, 0, 0, 0, noSizeNoMoveNoActivate);
        SetWindowPos(window, topmost, 0, 0, 0, 0, noSizeNoMoveNoActivate);
        SetWindowPos(window, notTopmost, 0, 0, 0, 0, noSizeNoMoveNoActivate);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    public static unsafe int Run(TestPicture picture)
    {
        HWND window;
        fixed (char* name = "Sarv.TestWindow")
        {
            PInvoke.RegisterClassEx(new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = WindowProcedure,
                hInstance = new HINSTANCE(PInvoke.GetModuleHandle((string?)null).DangerousGetHandle()),
                lpszClassName = name,
            });
            window = PInvoke.CreateWindowEx(default, "Sarv.TestWindow", "Sarv test picture", WINDOW_STYLE.WS_OVERLAPPEDWINDOW,
                100, 100, 1200, 800, default, null, null, null);
        }

        if (picture == TestPicture.PlantCell)
        {
            window = CoverScreen(window);
        }

        PInvoke.ShowWindow(window, picture == TestPicture.PlantCell ? SHOW_WINDOW_CMD.SW_SHOW : SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED);
        PInvoke.SetForegroundWindow(window);
        PutAbove(window);

        var bringToFront = false;
        var finished = false;
        new Thread(() =>
        {
            while (Console.ReadLine() is { } line)
            {
                bringToFront |= line == "front";
            }

            finished = true;
        }) { IsBackground = true }.Start();

        var (width, height) = (PictureWidth, PictureHeight);
        var pixels = new uint[PictureWidth * PictureHeight];
        if (picture == TestPicture.PlantCell)
        {
            var cell = PictureFile.Load(PlantCell.File);
            (width, height) = (cell.Width, cell.Height);
            pixels = MemoryMarshal.Cast<byte, uint>(cell.Bgra).ToArray();
        }

        var clock = Stopwatch.StartNew();
        var announced = false;
        TestPage? page = null;
        while (!Volatile.Read(ref finished))
        {
            while (PInvoke.PeekMessage(out var message, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                if (message.message == PInvoke.WM_QUIT)
                {
                    return 0;
                }

                PInvoke.TranslateMessage(message);
                PInvoke.DispatchMessage(message);
            }

            if (picture == TestPicture.Page)
            {
                page ??= new TestPage(window);
                page.Step();
            }
            else if (picture == TestPicture.PlantCell)
            {
                Paint(window, pixels, width, height);
            }
            else
            {
                Fill(pixels, picture, clock.Elapsed.TotalSeconds);
                Paint(window, pixels, width, height);
            }

            PInvoke.DwmFlush();

            if (!announced)
            {
                Console.WriteLine((nint)window);
                announced = true;
            }

            if (Volatile.Read(ref bringToFront))
            {
                Volatile.Write(ref bringToFront, false);
                PInvoke.BringWindowToTop(window);
                PInvoke.SetForegroundWindow(window);
                PutAbove(window);
                Console.WriteLine("done");
            }
        }

        return 0;
    }

    private static unsafe HWND CoverScreen(HWND unused)
    {
        PInvoke.DestroyWindow(unused);
        PInvoke.PeekMessage(out _, default, PInvoke.WM_QUIT, PInvoke.WM_QUIT, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE);
        var screen = Sarv.Windows.Monitors.All().Single(m => m.IsPrimary).Bounds;
        return PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOPMOST, "Sarv.TestWindow", "Sarv test picture", WINDOW_STYLE.WS_POPUP,
            (int)screen.X, (int)screen.Y, (int)screen.Width, (int)screen.Height, default, null, null, null);
    }

    private static void Fill(uint[] pixels, TestPicture picture, double seconds)
    {
        if (picture == TestPicture.Grey)
        {
            Array.Fill(pixels, 0xFF808080u);
            return;
        }

        for (var y = 0; y < PictureHeight; y++)
        {
            var row = Math.Sin((y * 0.05) + (seconds * 3));
            for (var x = 0; x < PictureWidth; x++)
            {
                var wave = (row + Math.Sin((x * 0.04) - (seconds * 4))) * 0.25;
                var green = (uint)(90 + (150 * (0.5 + wave)));
                var blue = (uint)(90 + (150 * (0.5 - wave)));
                pixels[(y * PictureWidth) + x] = (green << 8) | blue;
            }
        }
    }

    private static unsafe void Paint(HWND window, uint[] pixels, int width, int height)
    {
        PInvoke.GetClientRect(window, out var client);
        var info = new BITMAPINFO();
        info.bmiHeader = new()
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32,
        };
        var dc = PInvoke.GetDC(window);
        PInvoke.SetStretchBltMode(dc, STRETCH_BLT_MODE.COLORONCOLOR);
        fixed (uint* data = pixels)
        {
            PInvoke.StretchDIBits(dc, 0, 0, client.right, client.bottom, 0, 0, width, height,
                data, &info, DIB_USAGE.DIB_RGB_COLORS, ROP_CODE.SRCCOPY);
        }

        PInvoke.ReleaseDC(window, dc);
    }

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
