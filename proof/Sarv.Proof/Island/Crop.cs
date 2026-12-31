using Sarv.Core.Geometry;
using Sarv.Windows;

namespace Sarv.Proof.Island;

/// <summary>A part of a picture of the screen, as 0xRRGGBB, top row first.</summary>
internal sealed record Crop(uint[] Pixels, int Width, int Height)
{
    /// <param name="area">In screen pixels.</param>
    /// <param name="more">How many pixels to add on each side.</param>
    public static Crop Of(CapturedFrame frame, RectD area, int more)
    {
        var from = frame.Monitor.Bounds;
        var left = Math.Clamp((int)Math.Floor(area.X - from.X) - more, 0, frame.Width - 1);
        var top = Math.Clamp((int)Math.Floor(area.Y - from.Y) - more, 0, frame.Height - 1);
        var right = Math.Clamp((int)Math.Ceiling(area.Right - from.X) + more, left + 1, frame.Width);
        var bottom = Math.Clamp((int)Math.Ceiling(area.Bottom - from.Y) + more, top + 1, frame.Height);
        var pixels = new uint[(right - left) * (bottom - top)];
        for (var (y, i) = (top, 0); y < bottom; y++)
        {
            for (var x = left; x < right; x++, i++)
            {
                var at = (y * frame.Stride) + (x * 4);
                pixels[i] = (uint)((frame.Bgra[at + 2] << 16) | (frame.Bgra[at + 1] << 8) | frame.Bgra[at]);
            }
        }

        return new(pixels, right - left, bottom - top);
    }

    public bool IsPlain(uint colour) => Pixels.All(p => IsNear(p, colour));

    /// <summary>From the first to the last column that shows something else than the background.</summary>
    public int NotPlainWidth(uint background)
    {
        var (first, last) = (Width, -1);
        for (var i = 0; i < Pixels.Length; i++)
        {
            if (!IsNear(Pixels[i], background))
            {
                (first, last) = (Math.Min(first, i % Width), Math.Max(last, i % Width));
            }
        }

        return Math.Max(0, last - first + 1);
    }

    public int NotPlainHeight(uint background)
    {
        var rows = Enumerable.Range(0, Pixels.Length).Where(i => !IsNear(Pixels[i], background)).Select(i => i / Width).ToArray();
        return rows.Length == 0 ? 0 : rows[^1] - rows[0] + 1;
    }

    /// <summary>Whether clear magenta lies right beside the background, with nothing of the pill between them.</summary>
    public bool HasInkBesideBackground(uint background)
    {
        for (var i = 0; i < Pixels.Length; i++)
        {
            var p = Pixels[i];
            if ((p >> 16) > 200 && ((p >> 8) & 0xFF) < 60 && (p & 0xFF) > 200
                && ((i % Width > 0 && IsNear(Pixels[i - 1], background)) || (i % Width < Width - 1 && IsNear(Pixels[i + 1], background))
                    || (i >= Width && IsNear(Pixels[i - Width], background)) || (i + Width < Pixels.Length && IsNear(Pixels[i + Width], background))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Many pictures below each other, in two columns when that makes it easier to look at.</summary>
    public static Crop Sheet(IReadOnlyList<Crop> pictures, uint background)
    {
        const int gap = 6;
        var column = pictures.Max(p => p.Width) + gap;
        var half = (pictures.Sum(p => p.Height + gap) / 2) + pictures.Max(p => p.Height);
        var places = new List<(Crop Picture, int X, int Y)>();
        var (x, y, tallest) = (0, 0, 0);
        foreach (var picture in pictures)
        {
            if (x == 0 && y > 0 && y + picture.Height > half)
            {
                (x, y) = (column, 0);
            }

            places.Add((picture, x, y));
            y += picture.Height + gap;
            tallest = Math.Max(tallest, y);
        }

        var sheet = new Crop(new uint[2 * column * tallest], 2 * column, tallest);
        Array.Fill(sheet.Pixels, background);
        foreach (var (picture, left, top) in places)
        {
            for (var row = 0; row < picture.Height; row++)
            {
                Array.Copy(picture.Pixels, row * picture.Width, sheet.Pixels, ((top + row) * sheet.Width) + left, picture.Width);
            }
        }

        return sheet;
    }

    /// <summary>The same picture with every pixel as a block, to look at edges.</summary>
    public Crop Enlarged(int times)
    {
        var large = new uint[Pixels.Length * times * times];
        for (var i = 0; i < large.Length; i++)
        {
            var (x, y) = (i % (Width * times) / times, i / (Width * times) / times);
            large[i] = Pixels[(y * Width) + x];
        }

        return new(large, Width * times, Height * times);
    }

    public void Save(string path)
    {
        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes<uint>(Pixels).ToArray();
        var frame = new CapturedFrame(bytes, Width, Height, Width * 4, new("file", new(0, 0, Width, Height), 1, true));
        File.WriteAllBytes(path, frame.ToPng(Width, Height));
    }

    private static bool IsNear(uint a, uint b) =>
        Math.Abs((int)(a >> 16 & 0xFF) - (int)(b >> 16 & 0xFF)) <= 3
        && Math.Abs((int)(a >> 8 & 0xFF) - (int)(b >> 8 & 0xFF)) <= 3
        && Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF)) <= 3;
}
