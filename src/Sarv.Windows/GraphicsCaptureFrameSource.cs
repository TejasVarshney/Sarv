using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Sarv.Windows;

/// <summary>
/// Reads a monitor with Windows Graphics Capture. Unlike desktop duplication, it works whichever graphics card
/// the app runs on. The pointer is left out.
/// </summary>
public sealed class GraphicsCaptureFrameSource : IFrameSource
{
    private static readonly Guid CaptureItemId = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    private readonly object _gate = new();
    private readonly AutoResetEvent _arrived = new(false);
    private readonly MonitorInfo _monitor;
    private readonly ID3D11Device _device;
    private readonly IDirect3DDevice _captureDevice;
    private readonly GraphicsCaptureItem _item;
    private readonly Direct3D11CaptureFramePool _pool;
    private readonly GraphicsCaptureSession _session;
    private readonly ID3D11Texture2D _readable;
    private readonly int _width;
    private readonly int _height;
    private readonly FrameMemory _memory;
    private Direct3D11CaptureFrame? _latest;
    private volatile bool _lost;
    private bool _disposed;

    public GraphicsCaptureFrameSource(MonitorInfo monitor)
    {
        _monitor = monitor;
        var cleanUp = new Stack<IDisposable>();
        T Own<T>(T made) where T : IDisposable
        {
            cleanUp.Push(made);
            return made;
        }

        try
        {
            _device = Own(MonitorGraphics.CreateDevice(monitor.DeviceName));
            using (var threads = _device.QueryInterface<ID3D11Multithread>())
            {
                threads.SetMultithreadProtected(true);
            }

            _captureDevice = Own(ForCapture(_device));
            _item = ItemFor(monitor);
            var size = _item.Size;
            (_width, _height) = (size.Width, size.Height);
            _memory = new FrameMemory(_width * 4 * _height);
            _readable = Own(_device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)_width,
                Height = (uint)_height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new(1, 0),
                Usage = ResourceUsage.Staging,
                CPUAccessFlags = CpuAccessFlags.Read,
            }));

            _item.Closed += OnClosed;
            _pool = Own(Direct3D11CaptureFramePool.CreateFreeThreaded(_captureDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, size));
            _pool.FrameArrived += OnFrameArrived;
            _session = Own(_pool.CreateCaptureSession(_item));
            _session.IsCursorCaptureEnabled = false;
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
            {
                // Without this Windows draws a yellow frame around the screen. Windows 10 always does.
                _session.IsBorderRequired = false;
            }

            _session.StartCapture();
        }
        catch
        {
            while (cleanUp.TryPop(out var item))
            {
                item.Dispose();
            }

            _arrived.Dispose();
            throw;
        }
    }

    public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
    {
        frame = null;
        var clock = Stopwatch.StartNew();
        while (!_lost)
        {
            lock (_gate)
            {
                if (_latest is { } latest)
                {
                    _latest = null;
                    using (latest)
                    {
                        return Read(latest, out frame);
                    }
                }
            }

            var left = timeout - clock.Elapsed;
            if (left <= TimeSpan.Zero || !_arrived.WaitOne(left))
            {
                // After the graphics card was reset, pictures may just stop coming. That is not an unchanged screen.
                return _lost || _device.DeviceRemovedReason.Failure ? FrameStatus.AccessLost : FrameStatus.NoChange;
            }
        }

        return FrameStatus.AccessLost;
    }

    public void Recycle(CapturedFrame frame) => _memory.Recycle(frame);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _item.Closed -= OnClosed;
        _pool.FrameArrived -= OnFrameArrived;
        _session.Dispose();
        _pool.Dispose();
        lock (_gate)
        {
            _latest?.Dispose();
            _latest = null;
        }

        _memory.Close();
        _readable.Dispose();
        _captureDevice.Dispose();
        _device.Dispose();
        _arrived.Dispose();
    }

    private static unsafe IDirect3DDevice ForCapture(ID3D11Device device)
    {
        using var dxgi = device.QueryInterface<IDXGIDevice>();
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var made));
        try
        {
            return MarshalInterface<IDirect3DDevice>.FromAbi(made);
        }
        finally
        {
            Marshal.Release(made);
        }
    }

    private static GraphicsCaptureItem ItemFor(MonitorInfo monitor)
    {
        var handle = Monitors.HandleOf(monitor.DeviceName)
            ?? throw new InvalidOperationException($"The monitor {monitor.DeviceName} is not connected.");
        var interop = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem").AsInterface<IGraphicsCaptureItemInterop>();
        var made = interop.CreateForMonitor(handle, CaptureItemId);
        try
        {
            return GraphicsCaptureItem.FromAbi(made);
        }
        finally
        {
            Marshal.Release(made);
        }
    }

    private void OnClosed(GraphicsCaptureItem sender, object args)
    {
        _lost = true;
        Signal();
    }

    /// <summary>Keeps only the newest picture. Windows stops sending when old ones are not given back.</summary>
    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        lock (_gate)
        {
            if (_disposed || sender.TryGetNextFrame() is not { } next)
            {
                return;
            }

            _latest?.Dispose();
            _latest = next;
        }

        Signal();
    }

    private void Signal()
    {
        lock (_gate)
        {
            if (!_disposed)
            {
                _arrived.Set();
            }
        }
    }

    private unsafe FrameStatus Read(Direct3D11CaptureFrame latest, out CapturedFrame? frame)
    {
        frame = null;
        var size = latest.ContentSize;
        if (size.Width != _width || size.Height != _height)
        {
            // The resolution changed; the buffers no longer fit.
            return FrameStatus.AccessLost;
        }

        try
        {
            var access = CastExtensions.As<IDirect3DDxgiInterfaceAccess>(latest.Surface);
            using (var picture = new ID3D11Texture2D(access.GetInterface(typeof(ID3D11Texture2D).GUID)))
            {
                _device.ImmediateContext.CopyResource(_readable, picture);
            }

            _device.ImmediateContext.Map(_readable, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped).CheckError();
            try
            {
                var stride = _width * 4;
                var pixels = _memory.Take();
                fixed (byte* to = pixels)
                {
                    for (var y = 0; y < _height; y++)
                    {
                        Buffer.MemoryCopy((byte*)mapped.DataPointer + (y * mapped.RowPitch), to + (y * stride), stride, stride);
                    }
                }

                frame = _memory.Keep(new(pixels, _width, _height, stride, _monitor) { ComposedAt = latest.SystemRelativeTime });
                return FrameStatus.Ok;
            }
            finally
            {
                _device.ImmediateContext.Unmap(_readable, 0);
            }
        }
        catch (Exception e) when (e is SharpGenException or COMException)
        {
            // The graphics card was reset, for example by a driver update or waking from sleep.
            return FrameStatus.AccessLost;
        }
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
