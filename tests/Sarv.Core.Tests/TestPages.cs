using Sarv.Core.Tracking;

namespace Sarv.Core.Tests.Tracking;

/// <summary>Made-up pages of text to scroll around in.</summary>
internal static class TestPages
{
    public const int PageWidth = 800;
    public const int PageHeight = 3000;
    public const int ViewWidth = 600;
    public const int ViewHeight = 900;
    private const byte Paper = 250;
    private const byte Ink = 30;

    /// <summary>Lines of small upright strokes grouped into words, at a normal line spacing, with paragraph gaps.</summary>
    public static GrayFrame Page(int seed)
    {
        var random = new Random(seed);
        var pixels = new byte[PageWidth * PageHeight];
        Array.Fill(pixels, Paper);
        for (var line = 10; line + 16 < PageHeight; line += random.Next(8) == 0 ? 48 : 24)
        {
            var end = random.Next(PageWidth / 2, PageWidth);
            for (var x = 4; x < end; x += random.Next(6) == 0 ? 12 : 6)
            {
                Fill(pixels, PageWidth, x, line + random.Next(6), random.Next(1, 4), random.Next(5, 11), Ink);
                Fill(pixels, PageWidth, x, line + random.Next(12), random.Next(2, 6), 2, Ink);
            }
        }

        return new(pixels, PageWidth, PageHeight);
    }

    public static GrayFrame View(GrayFrame page, int x, int y, int width = ViewWidth, int height = ViewHeight)
    {
        var pixels = new byte[width * height];
        for (var row = 0; row < height; row++)
        {
            Array.Copy(page.Pixels, ((y + row) * page.Width) + x, pixels, row * width, width);
        }

        return new(pixels, width, height);
    }

    /// <summary>A drawing of ours that stayed still on the screen while the page moved, marked as ours.</summary>
    public static GrayFrame WithInk(GrayFrame view)
    {
        var pixels = (byte[])view.Pixels.Clone();
        var ignore = new bool[pixels.Length];
        for (var y = 200; y < 400; y++)
        {
            for (var x = 200; x < 400; x++)
            {
                pixels[(y * view.Width) + x] = (byte)((x + y) % 7 * 30);
                ignore[(y * view.Width) + x] = true;
            }
        }

        return new(pixels, view.Width, view.Height, ignore);
    }

    public static GrayFrame WithHeader(GrayFrame view)
    {
        var pixels = (byte[])view.Pixels.Clone();
        Array.Copy(Page(7).Pixels, pixels, 80 * view.Width);
        return new(pixels, view.Width, view.Height);
    }

    /// <summary>Identical rows of 24 pixels, like an empty spreadsheet with the same word in every cell.</summary>
    public static GrayFrame Rows(int scrolled)
    {
        var pixels = new byte[ViewWidth * ViewHeight];
        Array.Fill(pixels, Paper);
        for (var y = 0; y < ViewHeight; y++)
        {
            var inRow = (y + scrolled) % 24;
            for (var x = 0; x < ViewWidth; x++)
            {
                if (inRow == 0 || (inRow is > 6 and < 18 && x % 90 < 40 && x * 7 % 5 < 2))
                {
                    pixels[(y * ViewWidth) + x] = Ink;
                }
            }
        }

        return new(pixels, ViewWidth, ViewHeight);
    }

    public static GrayFrame Blank(byte shade)
    {
        var pixels = new byte[ViewWidth * ViewHeight];
        Array.Fill(pixels, shade);
        return new(pixels, ViewWidth, ViewHeight);
    }

    private static void Fill(byte[] pixels, int stride, int x, int y, int width, int height, byte shade)
    {
        for (var row = y; row < y + height; row++)
        {
            for (var column = x; column < Math.Min(x + width, stride); column++)
            {
                pixels[(row * stride) + column] = shade;
            }
        }
    }
}
