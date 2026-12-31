using Sarv.Core.Geometry;
using Sarv.Core.Tracking;
using Vortice.WIC;

namespace Sarv.Windows;

/// <summary>A picture of one monitor, held in memory only.</summary>
/// <param name="Bgra">Blue, green, red and an unused byte per pixel, top row first.</param>
/// <param name="Stride">Bytes from the start of one row to the start of the next.</param>
public sealed record CapturedFrame(byte[] Bgra, int Width, int Height, int Stride, MonitorInfo Monitor)
{
    /// <summary>When Windows put this picture together, on the clock of <see cref="System.Diagnostics.Stopwatch"/>.</summary>
    public TimeSpan ComposedAt { get; init; }

    /// <summary>Part of the picture in brightness only, for following a scrolling page. The part must lie inside the picture.</summary>
    public GrayFrame ToGray(int x, int y, int width, int height)
    {
        var grey = new byte[width * height];
        for (var row = 0; row < height; row++)
        {
            var from = Bgra.AsSpan(((y + row) * Stride) + (x * 4), width * 4);
            var to = grey.AsSpan(row * width, width);
            for (var i = 0; i < to.Length; i++)
            {
                to[i] = (byte)(((from[i * 4] * 29) + (from[(i * 4) + 1] * 150) + (from[(i * 4) + 2] * 77)) >> 8);
            }
        }

        return new(grey, width, height);
    }

    /// <summary>The picture as an opaque PNG, resized to the given size.</summary>
    public unsafe byte[] ToPng(int width, int height)
    {
        using var factory = new IWICImagingFactory();
        fixed (byte* pixels = Bgra)
        {
            using var full = factory.CreateBitmapFromMemory(
                (uint)Width, (uint)Height, PixelFormat.Format32bppBGR, (uint)Stride, (uint)(Stride * Height), pixels);
            using var resized = factory.CreateBitmapScaler();
            resized.Initialize(full, (uint)width, (uint)height, BitmapInterpolationMode.Fant);

            using var png = new MemoryStream();
            using (var encoder = factory.CreateEncoder(ContainerFormat.Png))
            {
                encoder.Initialize(png, BitmapEncoderCacheOption.NoCache);
                using var page = encoder.CreateNewFrame(out var options);
                options?.Dispose();
                page.Initialize(null);
                page.SetSize((uint)width, (uint)height);
                page.WriteSource(resized);
                page.Commit();
                encoder.Commit();
            }

            return png.ToArray();
        }
    }
}
