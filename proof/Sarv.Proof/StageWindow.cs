using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof;

/// <summary>
/// A window with a long page of text that scrolls and moves when it is told to, and says when it has. It runs in its
/// own process, stays on top so that nothing else covers it, and never takes the keyboard.
/// </summary>
internal static unsafe class StageWindow
{
    /// <summary>In place of a seed: the plant cell, and plain paper below it.</summary>
    public const int Plant = -1;

    private const int PageHeight = 6000;
    private const int LineHeight = 26;
    private static readonly WNDPROC WindowProcedure = PInvoke.DefWindowProc;

    private static readonly string[] Words =
        "the cell wall gives a plant its shape while the nucleus holds instructions for every part of it and water moves in through roots by osmosis light energy becomes sugar inside green chloroplasts".Split(' ');

    /// <summary>The window, started in another process.</summary>
    public sealed class Remote : IDisposable
    {
        private readonly Process _process;
        private readonly BlockingCollection<TimeSpan> _done = [];
        private readonly TaskCompletionSource<nint> _handle = new();

        public Remote(RectD bounds, int seed)
        {
            string Text(double number) => ((int)number).ToString(CultureInfo.InvariantCulture);
            _process = Process.Start(new ProcessStartInfo(
                Environment.ProcessPath!, ["stage-window", Text(bounds.X), Text(bounds.Y), Text(bounds.Width), Text(bounds.Height), Text(seed)])
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            })!;
            _process.OutputDataReceived += (_, line) =>
            {
                if (line.Data?.Split(' ') is ["done", var ticks])
                {
                    _done.Add(new(long.Parse(ticks, CultureInfo.InvariantCulture)));
                }
                else if (nint.TryParse(line.Data, out var handle))
                {
                    _handle.TrySetResult(handle);
                }
            };
            _process.BeginOutputReadLine();
            Handle = _handle.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        }

        public nint Handle { get; }

        /// <returns>When it stood there, on the clock of <see cref="Stopwatch"/>.</returns>
        public TimeSpan Scroll(int to, double seconds) => Tell(string.Create(CultureInfo.InvariantCulture, $"scroll {to} {seconds}"));

        public TimeSpan Move(Pt to) => Tell(string.Create(CultureInfo.InvariantCulture, $"move {(int)to.X} {(int)to.Y}"));

        public void Dispose()
        {
            _process.StandardInput.Close();
            if (!_process.WaitForExit(3000))
            {
                _process.Kill();
            }

            _process.Dispose();
        }

        private TimeSpan Tell(string what)
        {
            _process.StandardInput.WriteLine(what);
            return _done.TryTake(out var at, 10_000) ? at : throw new InvalidOperationException("The test window does not answer.");
        }
    }

    public static int Run(int x, int y, int width, int height, int seed)
    {
        HWND window;
        fixed (char* name = "Sarv.StageWindow")
        {
            PInvoke.RegisterClassEx(new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = WindowProcedure,
                hInstance = new HINSTANCE(PInvoke.GetModuleHandle((string?)null).DangerousGetHandle()),
                lpszClassName = name,
            });
        }

        window = PInvoke.CreateWindowEx(
            WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            "Sarv.StageWindow", "Sarv test page", WINDOW_STYLE.WS_POPUP, x, y, width, height, default, null, null, null);
        PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

        var told = new ConcurrentQueue<string[]>();
        var finished = false;
        new Thread(() =>
        {
            while (Console.ReadLine() is { } line)
            {
                told.Enqueue(line.Split(' '));
            }

            Volatile.Write(ref finished, true);
        }) { IsBackground = true }.Start();

        var page = seed == Plant ? PlantPage(width) : MakePage(width, seed);
        var (shown, from, to, seconds, start) = (-1, 0, 0, 0.0, TimeSpan.Zero);
        var isMoving = false;
        var clock = Stopwatch.StartNew();
        Paint(0);
        PInvoke.DwmFlush();
        Console.WriteLine((nint)window);
        while (!Volatile.Read(ref finished))
        {
            while (PInvoke.PeekMessage(out var message, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                PInvoke.TranslateMessage(message);
                PInvoke.DispatchMessage(message);
            }

            if (!isMoving && told.TryDequeue(out var order))
            {
                if (order is ["scroll", var position, var length])
                {
                    (from, to, seconds, start) = (shown, int.Parse(position), double.Parse(length, CultureInfo.InvariantCulture), clock.Elapsed);
                    isMoving = true;
                }
                else if (order is ["move", var left, var top])
                {
                    const uint noSizeNoOrderNoActivate = 0x1 | 0x4 | 0x10;
                    SetWindowPos(window, 0, int.Parse(left), int.Parse(top), 0, 0, noSizeNoOrderNoActivate);
                    Paint(shown);
                    Done();
                }
            }

            if (isMoving)
            {
                var share = seconds == 0 ? 1 : Math.Min(1, (clock.Elapsed - start).TotalSeconds / seconds);
                Paint(from + (int)Math.Round((to - from) * (1 - Math.Pow(1 - share, 3))));
                if (share == 1)
                {
                    isMoving = false;
                    Done();
                }
            }

            PInvoke.DwmFlush();
        }

        return 0;

        void Paint(int position)
        {
            var dc = PInvoke.GetDC(window);
            PInvoke.BitBlt(dc, 0, 0, width, height, page, 0, position, ROP_CODE.SRCCOPY);
            PInvoke.ReleaseDC(window, dc);
            shown = position;
        }

        static void Done() => Console.WriteLine($"done {Stopwatch.GetElapsedTime(0).Ticks}");
    }

    private static HDC MakePage(int width, int seed)
    {
        var screen = PInvoke.GetDC(default);
        var page = PInvoke.CreateCompatibleDC(screen);
        PInvoke.SelectObject(page, (HGDIOBJ)PInvoke.CreateCompatibleBitmap(screen, width, PageHeight).Value);
        PInvoke.ReleaseDC(default, screen);
        PInvoke.PatBlt(page, 0, 0, width, PageHeight, ROP_CODE.WHITENESS);
        var font = new LOGFONTW { lfHeight = -18, lfWeight = 400, lfCharSet = FONT_CHARSET.DEFAULT_CHARSET, lfQuality = FONT_QUALITY.CLEARTYPE_QUALITY };
        font.lfFaceName = "Segoe UI";
        PInvoke.SelectObject(page, (HGDIOBJ)PInvoke.CreateFontIndirect(&font).Value);
        var random = new Random(seed);
        for (var y = 10; y < PageHeight; y += random.Next(6) == 0 ? LineHeight * 2 : LineHeight)
        {
            var line = string.Join(' ', Enumerable.Range(0, random.Next(8, 26)).Select(_ => Words[random.Next(Words.Length)]));
            fixed (char* text = line)
            {
                PInvoke.TextOut(page, 40, y, text, line.Length);
            }
        }

        return page;
    }

    /// <summary>What the window shows of the plant cell's page when it is scrolled to there.</summary>
    public static CapturedFrame PlantAt(int position)
    {
        var cell = PictureFile.Load(PlantCell.File);
        var shown = new byte[cell.Bgra.Length];
        for (var y = 0; y < cell.Height; y++)
        {
            var from = Math.Min(y + position, cell.Height - 1);
            cell.Bgra.AsSpan(from * cell.Stride, cell.Stride).CopyTo(shown.AsSpan(y * cell.Stride));
        }

        return cell with { Bgra = shown };
    }

    /// <summary>The last row of the picture is plain, and goes on below it.</summary>
    private static HDC PlantPage(int width)
    {
        var cell = PictureFile.Load(PlantCell.File);
        if (cell.Width != width)
        {
            throw new InvalidOperationException("The plant cell needs a window as wide as its picture.");
        }

        var screen = PInvoke.GetDC(default);
        var page = PInvoke.CreateCompatibleDC(screen);
        PInvoke.SelectObject(page, (HGDIOBJ)PInvoke.CreateCompatibleBitmap(screen, width, PageHeight).Value);
        PInvoke.ReleaseDC(default, screen);
        var format = new BITMAPINFO();
        format.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        (format.bmiHeader.biWidth, format.bmiHeader.biHeight, format.bmiHeader.biPlanes, format.bmiHeader.biBitCount) = (width, -cell.Height, 1, 32);
        fixed (byte* pixels = cell.Bgra)
        {
            PInvoke.StretchDIBits(page, 0, 0, width, cell.Height, 0, 0, width, cell.Height, pixels, &format, DIB_USAGE.DIB_RGB_COLORS, ROP_CODE.SRCCOPY);
        }

        PInvoke.StretchBlt(page, 0, cell.Height, width, PageHeight - cell.Height, page, 0, cell.Height - 1, width, 1, ROP_CODE.SRCCOPY);
        return page;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}

/// <summary>Knows only the test windows. The real tracker is made in stage 1c.</summary>
internal sealed class StageWindows : IWindowTracker
{
    private readonly nint[] _windows;
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _watching;

    /// <param name="windows">Topmost first.</param>
    public StageWindows(params nint[] windows)
    {
        _windows = windows;
        _watching = new Thread(Watch) { IsBackground = true };
        _watching.Start();
    }

    /// <summary>Set to stop asking where the windows are. The real tracker is told by Windows and does nothing at rest.</summary>
    public volatile bool IsStill;

    public event Action? Changed;

    public IReadOnlyList<WindowPlace> All() => [.. _windows.Select(w => Where(w)!)];

    public long? WindowAt(Pt point) => All().FirstOrDefault(w => w.Bounds.Contains(point))?.Id;

    public WindowPlace? Where(long windowId)
    {
        PInvoke.GetWindowRect((HWND)(nint)windowId, out var r);
        return new(windowId, new(r.left, r.top, r.right - r.left, r.bottom - r.top), false);
    }

    public double VisibleShare(long windowId, RectD area)
    {
        var shown = area.Intersect(Where(windowId)!.Bounds);
        return shown.Width * shown.Height / (area.Width * area.Height);
    }

    /// <summary>There is no island and no settings window here.</summary>
    public IReadOnlyList<RectD> Ours() => [];

    public bool IsUnderOurs(long windowId, RectD area) => false;

    public void Dispose()
    {
        _stop.Cancel();
        _watching.Join();
    }

    private void Watch()
    {
        var before = All();
        while (!_stop.IsCancellationRequested)
        {
            if (IsStill)
            {
                _stop.Token.WaitHandle.WaitOne(1000);
                continue;
            }

            Thread.Sleep(8);
            var now = All();
            if (!now.SequenceEqual(before))
            {
                before = now;
                Changed?.Invoke();
            }
        }
    }
}
