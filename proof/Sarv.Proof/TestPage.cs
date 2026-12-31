using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Sarv.Proof;

/// <summary>A long page of real text that scrolls itself: glides, jumps and pauses, like a person reading.</summary>
internal sealed unsafe class TestPage
{
    private const int PageHeight = 5000;
    private const int LineHeight = 26;
    private static readonly string[] Words =
        "the cell wall gives a plant its shape while the nucleus holds instructions for every part of it and water moves in through roots by osmosis light energy becomes sugar inside green chloroplasts".Split(' ');

    // Each step: how far to scroll, and over how long. Zero time is a jump, like Page Down.
    private static readonly (int By, double Seconds)[] Steps =
        [(120, 0.15), (300, 0.4), (-240, 0.3), (700, 0), (500, 0.5), (-700, 0), (900, 0.8), (-60, 0.1), (-1520, 1.0), (800, 0), (800, 0), (-1600, 0.6)];

    /// <summary>How long the page rests after each step.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.8);

    private readonly HWND _window;
    private readonly HDC _page;
    private readonly int _width;
    private readonly int _height;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _step = -1;
    private double _stepStart;
    private int _from;
    private int _shown = -1;
    private bool _reported = true;

    public TestPage(HWND window)
    {
        _window = window;
        PInvoke.GetClientRect(window, out var client);
        (_width, _height) = (client.right, client.bottom);
        var screen = PInvoke.GetDC(window);
        _page = PInvoke.CreateCompatibleDC(screen);
        PInvoke.SelectObject(_page, (HGDIOBJ)PInvoke.CreateCompatibleBitmap(screen, _width, PageHeight).Value);
        PInvoke.ReleaseDC(window, screen);
        PInvoke.PatBlt(_page, 0, 0, _width, PageHeight, ROP_CODE.WHITENESS);
        var font = new LOGFONTW { lfHeight = -18, lfWeight = 400, lfCharSet = FONT_CHARSET.DEFAULT_CHARSET, lfQuality = FONT_QUALITY.CLEARTYPE_QUALITY };
        font.lfFaceName = "Segoe UI";
        PInvoke.SelectObject(_page, (HGDIOBJ)PInvoke.CreateFontIndirect(&font).Value);

        var random = new Random(5);
        for (var y = 10; y < PageHeight; y += random.Next(6) == 0 ? LineHeight * 2 : LineHeight)
        {
            var line = string.Join(' ', Enumerable.Range(0, random.Next(8, 26)).Select(_ => Words[random.Next(Words.Length)]));
            fixed (char* text = line)
            {
                PInvoke.TextOut(_page, 40, y, text, line.Length);
            }
        }
    }

    /// <summary>Draws the page where it should be now, and reports a stop once it has been drawn there.</summary>
    public void Step()
    {
        var now = _clock.Elapsed.TotalSeconds;
        var length = _step < 0 ? 1.5 : Steps[_step].Seconds + Pause.TotalSeconds;
        if (now - _stepStart > length && _step < Steps.Length - 1)
        {
            _from += _step < 0 ? 0 : Steps[_step].By;
            _step++;
            _stepStart = now;
            _reported = false;
        }

        var position = _from;
        if (_step >= 0)
        {
            var (by, seconds) = Steps[_step];
            var share = seconds == 0 ? 1 : Math.Min(1, (now - _stepStart) / seconds);
            position += (int)Math.Round(by * (1 - Math.Pow(1 - share, 3)));
        }

        if (position != _shown)
        {
            var dc = PInvoke.GetDC(_window);
            PInvoke.BitBlt(dc, 0, 0, _width, _height, _page, 0, position, ROP_CODE.SRCCOPY);
            PInvoke.ReleaseDC(_window, dc);
            _shown = position;
        }

        if (!_reported && _step >= 0 && now - _stepStart >= Steps[_step].Seconds)
        {
            _reported = true;
            Console.WriteLine($"stop {position} {Stopwatch.GetElapsedTime(0).Ticks}");
        }
    }
}
