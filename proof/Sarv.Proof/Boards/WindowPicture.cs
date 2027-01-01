using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Proof.Island;
using Sarv.Windows;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Sarv.Proof.Boards;

/// <summary>Takes pictures of one window by itself. What is above or beside it is never in them.</summary>
internal sealed class WindowPicture : IDisposable
{
    private static readonly Guid CaptureItemId = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    private readonly ID3D11Device _device;
    private readonly IDirect3DDevice _captureDevice;
    private readonly GraphicsCaptureItem _item;

    /// <param name="monitor">Whose graphics card draws the window.</param>
    public WindowPicture(nint window, MonitorInfo monitor)
    {
        _device = MonitorGraphics.CreateDevice(monitor.DeviceName);
        using (var dxgi = _device.QueryInterface<IDXGIDevice>())
        {
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var made));
            _captureDevice = MarshalInterface<IDirect3DDevice>.FromAbi(made);
            Marshal.Release(made);
        }

        var item = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem").AsInterface<IGraphicsCaptureItemInterop>()
            .CreateForWindow(window, CaptureItemId);
        _item = GraphicsCaptureItem.FromAbi(item);
        Marshal.Release(item);
    }

    /// <returns>The window as it is now; null when Windows gives no picture of it within a second.</returns>
    public Crop? Take()
    {
        // A new session each time, because its first picture is always one of now.
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_captureDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _item.Size);
        using var session = pool.CreateCaptureSession(_item);
        session.IsCursorCaptureEnabled = false;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
        {
            session.IsBorderRequired = false;
        }

        session.StartCapture();
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 1000; Thread.Sleep(1))
        {
            using var frame = pool.TryGetNextFrame();
            if (frame is not null)
            {
                return Read(frame);
            }
        }

        return null;
    }

    public void Dispose()
    {
        _captureDevice.Dispose();
        _device.Dispose();
    }

    private Crop Read(Direct3D11CaptureFrame frame)
    {
        var access = CastExtensions.As<IDirect3DDxgiInterfaceAccess>(frame.Surface);
        using var picture = new ID3D11Texture2D(access.GetInterface(typeof(ID3D11Texture2D).GUID));
        using var readable = _device.CreateTexture2D(picture.Description with
        {
            Usage = ResourceUsage.Staging, BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.Read, MiscFlags = ResourceOptionFlags.None,
        });
        _device.ImmediateContext.CopyResource(readable, picture);
        var (width, height) = (frame.ContentSize.Width, frame.ContentSize.Height);
        var pixels = new uint[width * height];
        _device.ImmediateContext.Map(readable, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped).CheckError();
        try
        {
            var row = new int[width];
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(mapped.DataPointer + (nint)(y * mapped.RowPitch), row, 0, width);
                for (var x = 0; x < width; x++)
                {
                    pixels[(y * width) + x] = (uint)row[x] & 0xFFFFFF;
                }
            }
        }
        finally
        {
            _device.ImmediateContext.Unmap(readable, 0);
        }

        return new(pixels, width, height);
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);

    [ComImport]
    [Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        nint CreateForWindow(nint window, in Guid iid);

        nint CreateForMonitor(nint monitor, in Guid iid);
    }

    [ComImport]
    [Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDxgiInterfaceAccess
    {
        nint GetInterface(in Guid iid);
    }
}
