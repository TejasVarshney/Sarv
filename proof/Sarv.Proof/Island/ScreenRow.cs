using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Sarv.Proof.Island;

/// <summary>
/// Reads one row of pixels off the screen, over and over. Windows' screen capture gives about 60 pictures a second
/// at most, which is too few to tell whether something moves smoothly.
/// </summary>
internal sealed unsafe class ScreenRow : IDisposable
{
    private readonly HDC _screen = PInvoke.GetDC(default);
    private readonly HDC _memory;
    private readonly HBITMAP _bitmap;
    private readonly uint* _pixels;
    private readonly int _x;
    private readonly int _y;
    private readonly int _width;

    public ScreenRow(int x, int y, int width)
    {
        (_x, _y, _width) = (x, y, width);
        _memory = PInvoke.CreateCompatibleDC(_screen);
        var info = new BITMAPINFO();
        info.bmiHeader = new() { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -1, biPlanes = 1, biBitCount = 32 };
        void* bits;
        _bitmap = PInvoke.CreateDIBSection(_memory, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        _pixels = (uint*)bits;
        PInvoke.SelectObject(_memory, (HGDIOBJ)_bitmap.Value);
    }

    /// <summary>The row as it is shown, and when that was. Windows itself makes this wait for a refresh.</summary>
    public (Crop Row, TimeSpan At) Next()
    {
        PInvoke.BitBlt(_memory, 0, 0, _width, 1, _screen, _x, _y, ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT);
        var at = Stopwatch.GetElapsedTime(0);
        var row = new uint[_width];
        for (var i = 0; i < _width; i++)
        {
            row[i] = _pixels[i] & 0xFFFFFF;
        }

        return (new(row, _width, 1), at);
    }

    public void Dispose()
    {
        PInvoke.DeleteDC(_memory);
        PInvoke.DeleteObject((HGDIOBJ)_bitmap.Value);
        PInvoke.ReleaseDC(default, _screen);
    }
}
