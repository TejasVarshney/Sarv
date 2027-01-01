using Vortice.WIC;

namespace Sarv.Board.Pictures;

/// <summary>Turns a picture from the internet into one of our own.</summary>
internal static class ForeignPicture
{
    /// <summary>Twice the width of a column, so that it stays sharp when the student comes closer.</summary>
    private const int Widest = 1120;

    /// <summary>A small file can hold a picture that would fill the memory.</summary>
    private const long MostPixels = 50_000_000;

    /// <returns>An opaque PNG. What can be seen through is white, as on the page it was made for: black lines would be lost on a dark board.</returns>
    /// <exception cref="InvalidDataException">It is no PNG or JPEG, or too large.</exception>
    /// <remarks>One that is broken gives the exception of Windows.</remarks>
    public static unsafe (byte[] Png, int Width, int Height) Read(byte[] file)
    {
        // Windows can read many kinds, and the fewer of them are open to strangers the better.
        if (!file.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) && !file.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            throw new InvalidDataException("This is no PNG or JPEG.");
        }

        using var pictures = new IWICImagingFactory();
        using var bytes = new MemoryStream(file);
        using var decoder = pictures.CreateDecoderFromStream(bytes, DecodeOptions.CacheOnDemand);
        using var first = decoder.GetFrame(0);
        var size = first.Size;
        if ((long)size.Width * size.Height is <= 0 or > MostPixels)
        {
            throw new InvalidDataException("The picture is too large.");
        }

        using var plain = pictures.CreateFormatConverter();
        plain.Initialize(first, PixelFormat.Format32bppPBGRA, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
        var (width, height) = size.Width <= Widest ? (size.Width, size.Height) : (Widest, Math.Max(1, (int)Math.Round((double)size.Height * Widest / size.Width)));
        using var fitting = pictures.CreateBitmapScaler();
        fitting.Initialize(plain, (uint)width, (uint)height, BitmapInterpolationMode.Fant);
        var pixels = new byte[width * height * 4];
        fixed (byte* at = pixels)
        {
            var (stride, length) = ((uint)(width * 4), (uint)pixels.Length);
            fitting.CopyPixels(stride, length, (nint)at);
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var white = (byte)(255 - at[i + 3]);
                (at[i], at[i + 1], at[i + 2]) = ((byte)(at[i] + white), (byte)(at[i + 1] + white), (byte)(at[i + 2] + white));
            }

            using var opaque = pictures.CreateBitmapFromMemory((uint)width, (uint)height, PixelFormat.Format32bppBGR, stride, length, at);
            using var png = new MemoryStream();
            using (var encoder = pictures.CreateEncoder(ContainerFormat.Png))
            {
                encoder.Initialize(png, BitmapEncoderCacheOption.NoCache);
                using var frame = encoder.CreateNewFrame(out var options);
                options?.Dispose();
                frame.Initialize(null);
                frame.SetSize((uint)width, (uint)height);
                frame.WriteSource(opaque);
                frame.Commit();
                encoder.Commit();
            }

            return (png.ToArray(), width, height);
        }
    }
}
