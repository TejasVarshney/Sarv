using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Shell;

/// <summary>A round slate with one dot of the student's ink: the island in small. While Sarv is paused, two strokes of chalk.</summary>
internal static class SarvIcon
{
    private const int Fine = 4;

    /// <returns>Give it to DestroyIcon in the end.</returns>
    public static unsafe HICON Make(int size, int ink, bool isPaused)
    {
        var pixels = new uint[size * size];
        for (var i = 0; i < pixels.Length; i++)
        {
            var (a, r, g, b) = (0, 0, 0, 0);
            for (var part = 0; part < Fine * Fine; part++)
            {
                // From -1 to 1 in both directions.
                var x = ((((i % size) + (((part % Fine) + 0.5) / Fine)) / size) * 2) - 1;
                var y = ((((i / size) + (((part / Fine) + 0.5) / Fine)) / size) * 2) - 1;
                if (ColourAt(x, y, ink, isPaused) is { } colour)
                {
                    (a, r, g, b) = (a + 1, r + ((colour >> 16) & 0xFF), g + ((colour >> 8) & 0xFF), b + (colour & 0xFF));
                }
            }

            if (a > 0)
            {
                pixels[i] = ((uint)(a * 255 / (Fine * Fine)) << 24) | ((uint)(r / a) << 16) | ((uint)(g / a) << 8) | (uint)(b / a);
            }
        }

        var mask = new byte[size * ((size + 15) / 16) * 2];
        fixed (uint* colours = pixels)
        fixed (byte* nothing = mask)
        {
            var picture = PInvoke.CreateBitmap(size, size, 1, 32, colours);
            var shape = PInvoke.CreateBitmap(size, size, 1, 1, nothing);
            var parts = new ICONINFO { fIcon = true, hbmColor = picture, hbmMask = shape };
            var icon = PInvoke.CreateIconIndirect(&parts);
            PInvoke.DeleteObject(picture);
            PInvoke.DeleteObject(shape);
            return icon;
        }
    }

    private static int? ColourAt(double x, double y, int ink, bool isPaused)
    {
        const int slate = 0x14201D, edge = 0x7E918A, chalk = 0xF0F4EE;
        var far = Math.Sqrt((x * x) + (y * y));
        if (far > 0.98)
        {
            return null;
        }

        // The edge is light enough to find the icon on a dark taskbar.
        if (far > 0.84)
        {
            return edge;
        }

        return isPaused
            ? Math.Abs(Math.Abs(x) - 0.26) < 0.12 && Math.Abs(y) < 0.4 ? chalk : slate
            : far < 0.42 ? ink : slate;
    }
}
