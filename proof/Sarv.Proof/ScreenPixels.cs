using Sarv.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Sarv.Proof;

/// <summary>Reads single pixels of what Windows is really showing. Nothing is kept.</summary>
internal static class ScreenPixels
{
    public static unsafe (byte R, byte G, byte B) At(Pt point)
    {
        var screen = PInvoke.GetDC(default);
        var memory = PInvoke.CreateCompatibleDC(screen);
        var info = new BITMAPINFO();
        info.bmiHeader = new() { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = 1, biHeight = -1, biPlanes = 1, biBitCount = 32 };
        void* bits;
        var bitmap = PInvoke.CreateDIBSection(memory, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        try
        {
            PInvoke.SelectObject(memory, (HGDIOBJ)bitmap.Value);
            PInvoke.BitBlt(memory, 0, 0, 1, 1, screen, (int)point.X, (int)point.Y, ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT);
            var p = (byte*)bits;
            return (p[2], p[1], p[0]);
        }
        finally
        {
            PInvoke.DeleteDC(memory);
            PInvoke.DeleteObject((HGDIOBJ)bitmap.Value);
            PInvoke.ReleaseDC(default, screen);
        }
    }

    /// <summary>The proof's strokes are magenta and its test pictures never are.</summary>
    public static bool IsInk((byte R, byte G, byte B) c) => c.R > 200 && c.B > 200 && c.G < 90;
}
