using System.Runtime.InteropServices;
using Sarv.Windows;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.WIC;

namespace Sarv.Proof;

/// <summary>Draws into a PNG file instead of on the screen.</summary>
internal static class PictureFile
{
    public static CapturedFrame Load(string path)
    {
        using var file = File.OpenRead(path);
        return Load(file);
    }

    /// <summary>In memory only: what is in it may be the owner's screen.</summary>
    public static unsafe CapturedFrame Load(Stream png)
    {
        using var factory = new IWICImagingFactory();
        using var decoder = factory.CreateDecoderFromStream(png, DecodeOptions.CacheOnLoad);
        using var page = decoder.GetFrame(0);
        using var plain = factory.CreateFormatConverter();
        plain.Initialize(page, Vortice.WIC.PixelFormat.Format32bppBGR, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
        var (width, height) = (plain.Size.Width, plain.Size.Height);
        var pixels = new byte[width * height * 4];
        fixed (byte* to = pixels)
        {
            plain.CopyPixels((uint)(width * 4), (uint)pixels.Length, (nint)to);
        }

        return new(pixels, width, height, width * 4, new("file", new(0, 0, width, height), 1, true));
    }

    public static void Save(string path, int width, int height, Action<ID2D1DeviceContext> draw)
    {
        using var device = MonitorGraphics.CreateDevice(Monitors.All().Single(m => m.IsPrimary).DeviceName);
        using var dxgi = device.QueryInterface<IDXGIDevice>();
        using var factory = D2D1.D2D1CreateFactory<ID2D1Factory1>();
        using var d2d = factory.CreateDevice(dxgi);
        using var context = d2d.CreateDeviceContext(DeviceContextOptions.None);
        var description = new Texture2DDescription
        {
            Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new(1, 0), BindFlags = BindFlags.RenderTarget,
        };
        using var texture = device.CreateTexture2D(description);
        using (var surface = texture.QueryInterface<IDXGISurface>())
        using (var target = context.CreateBitmapFromDxgiSurface(surface))
        {
            context.Target = target;
            context.BeginDraw();
            context.Clear(new Vortice.Mathematics.Color4(0.97f, 0.97f, 0.95f, 1));
            draw(context);
            context.EndDraw().CheckError();
            context.Target = null;
        }

        using var readable = device.CreateTexture2D(description with
        {
            BindFlags = BindFlags.None, Usage = ResourceUsage.Staging, CPUAccessFlags = CpuAccessFlags.Read,
        });
        device.ImmediateContext.CopyResource(readable, texture);
        device.ImmediateContext.Map(readable, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped).CheckError();
        var pixels = new byte[mapped.RowPitch * height];
        Marshal.Copy(mapped.DataPointer, pixels, 0, pixels.Length);
        device.ImmediateContext.Unmap(readable, 0);
        var frame = new CapturedFrame(pixels, width, height, (int)mapped.RowPitch, new("file", new(0, 0, width, height), 1, true));
        File.WriteAllBytes(path, frame.ToPng(width, height));
    }
}
