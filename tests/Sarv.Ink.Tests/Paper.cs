using System.Numerics;
using Vortice.Direct2D1;
using Vortice.WIC;

namespace Sarv.Ink.Tests;

/// <summary>A see-through picture in memory to draw on, without a window or a graphics card.</summary>
internal sealed class Paper : IDisposable
{
    private readonly IWICImagingFactory _pictures = new();
    private readonly IWICBitmap _bitmap;
    private readonly ID2D1Factory1 _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>();
    private readonly ID2D1RenderTarget _target;

    public Paper(int width, int height)
    {
        (Width, Height) = (width, height);
        _bitmap = _pictures.CreateBitmap((uint)width, (uint)height, PixelFormat.Format32bppPBGRA, BitmapCreateCacheOption.CacheOnLoad);
        _target = _factory.CreateWicBitmapRenderTarget(_bitmap, new RenderTargetProperties());
        Context = _target.QueryInterface<ID2D1DeviceContext>();
    }

    public int Width { get; }

    public int Height { get; }

    public ID2D1DeviceContext Context { get; }

    public ID2D1Factory Shapes => _factory;

    /// <summary>The picture after drawing, four bytes for each pixel: blue, green, red, and how much ink there is.</summary>
    public unsafe byte[] Paint(Action draw)
    {
        Context.BeginDraw();
        Context.Transform = Matrix3x2.Identity;
        Context.Clear(new Vortice.Mathematics.Color4(0, 0, 0, 0));
        draw();
        Context.EndDraw().CheckError();
        var pixels = new byte[Width * Height * 4];
        fixed (byte* to = pixels)
        {
            _bitmap.CopyPixels((uint)(Width * 4), (uint)pixels.Length, (nint)to);
        }

        return pixels;
    }

    /// <summary>Where there is ink.</summary>
    public IEnumerable<(int X, int Y)> Ink(byte[] pixels) =>
        Enumerable.Range(0, Width * Height).Where(i => pixels[(i * 4) + 3] > 0).Select(i => (i % Width, i / Width));

    /// <summary>A PNG of one colour.</summary>
    public static byte[] Png(int width, int height)
    {
        using var pictures = new IWICImagingFactory();
        using var bitmap = pictures.CreateBitmap((uint)width, (uint)height, PixelFormat.Format32bppPBGRA, BitmapCreateCacheOption.CacheOnLoad);
        using (var factory = D2D1.D2D1CreateFactory<ID2D1Factory1>())
        using (var target = factory.CreateWicBitmapRenderTarget(bitmap, new RenderTargetProperties()))
        {
            target.BeginDraw();
            target.Clear(new Vortice.Mathematics.Color4(0.2f, 0.4f, 0.8f, 1));
            target.EndDraw().CheckError();
        }

        using var png = new MemoryStream();
        using (var encoder = pictures.CreateEncoder(ContainerFormat.Png))
        {
            encoder.Initialize(png, BitmapEncoderCacheOption.NoCache);
            using var frame = encoder.CreateNewFrame(out var options);
            options?.Dispose();
            frame.Initialize(null);
            frame.SetSize((uint)width, (uint)height);
            frame.WriteSource(bitmap);
            frame.Commit();
            encoder.Commit();
        }

        return png.ToArray();
    }

    public void Dispose()
    {
        Context.Dispose();
        _target.Dispose();
        _factory.Dispose();
        _bitmap.Dispose();
        _pictures.Dispose();
    }
}
