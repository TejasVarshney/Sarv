using Sarv.Windows;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Windows.Win32;
using Windows.Win32.Foundation;
using AlphaMode = Vortice.DXGI.AlphaMode;

namespace Sarv.Overlay;

/// <summary>The picture inside an overlay window.</summary>
internal interface IOverlaySurface : IDisposable
{
    /// <summary>The graphics card was reset, so nothing is shown any more. Comes on any thread.</summary>
    event Action? Lost;

    /// <summary>Clears, draws and shows the result on the screen's next refresh.</summary>
    void Draw(Action<ID2D1DeviceContext> draw);
}

/// <summary>A see-through Direct2D surface composed by Windows.</summary>
internal sealed class OverlaySurface : IOverlaySurface
{
    private readonly Stack<IDisposable> _owned = new();
    private readonly IDXGISwapChain2 _swapChain;
    private readonly HANDLE _ready;
    private readonly ID2D1DeviceContext _context;

    public OverlaySurface(nint window, string monitorDeviceName, int width, int height)
    {
        try
        {
            var device = Own(MonitorGraphics.CreateDevice(monitorDeviceName));
            Own(new ResetWatch(device, () => Lost?.Invoke()));
            var dxgiDevice = Own(device.QueryInterface<IDXGIDevice>());

            using (var factory = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false))
            {
                using var swapChain = factory.CreateSwapChainForComposition(device, new SwapChainDescription1
                {
                    Width = (uint)width,
                    Height = (uint)height,
                    Format = Format.B8G8R8A8_UNorm,
                    SampleDescription = new(1, 0),
                    BufferUsage = Usage.RenderTargetOutput,
                    BufferCount = 2,
                    Scaling = Scaling.Stretch,
                    SwapEffect = SwapEffect.FlipSequential,
                    AlphaMode = AlphaMode.Premultiplied,
                    Flags = SwapChainFlags.FrameLatencyWaitableObject,
                });
                _swapChain = Own(swapChain.QueryInterface<IDXGISwapChain2>());
            }

            _swapChain.MaximumFrameLatency = 1;
            _ready = new HANDLE(_swapChain.FrameLatencyWaitableObject);

            var d2dFactory = Own(D2D1.D2D1CreateFactory<ID2D1Factory1>());
            var d2dDevice = Own(d2dFactory.CreateDevice(dxgiDevice));
            _context = Own(d2dDevice.CreateDeviceContext(DeviceContextOptions.None));

            // 96 dpi makes one Direct2D unit exactly one physical pixel, whatever Windows' scaling is.
            using (var backBuffer = _swapChain.GetBuffer<IDXGISurface>(0))
            {
                var target = Own(_context.CreateBitmapFromDxgiSurface(backBuffer, new BitmapProperties1(
                    new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                    96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw)));
                _context.Target = target;
            }

            var composition = Own(DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgiDevice));
            composition.CreateTargetForHwnd(window, true, out var compositionTarget).CheckError();
            Own(compositionTarget);
            composition.CreateVisual(out var visual).CheckError();
            Own(visual);
            visual.SetContent(_swapChain).CheckError();
            compositionTarget.SetRoot(visual).CheckError();
            composition.Commit().CheckError();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public event Action? Lost;

    public void Draw(Action<ID2D1DeviceContext> draw)
    {
        // Waiting for a free frame here, rather than after presenting, keeps the drawing current.
        PInvoke.WaitForSingleObject(_ready, 1000);

        _context.BeginDraw();
        try
        {
            _context.Clear(new Vortice.Mathematics.Color4(0, 0, 0, 0));
            draw(_context);
        }
        catch
        {
            // Whatever Direct2D says about a picture that was broken off only hides why it was.
            _context.EndDraw();
            throw;
        }

        _context.EndDraw().CheckError();
        _swapChain.Present(1, PresentFlags.None).CheckError();
    }

    public void Dispose()
    {
        if (_context is not null)
        {
            _context.Target = null;
        }

        while (_owned.TryPop(out var item))
        {
            item.Dispose();
        }

        if (_ready != default)
        {
            PInvoke.CloseHandle(_ready);
        }
    }

    private T Own<T>(T item) where T : IDisposable
    {
        _owned.Push(item);
        return item;
    }

    /// <summary>Says when the graphics card was reset, also while nothing is drawn.</summary>
    private sealed class ResetWatch : IDisposable
    {
        private readonly AutoResetEvent _reset = new(false);
        private readonly ID3D11Device4 _device;
        private readonly int _registration;
        private readonly RegisteredWaitHandle _waiting;

        public ResetWatch(ID3D11Device device, Action tell)
        {
            _device = device.QueryInterface<ID3D11Device4>();
            _registration = _device.RegisterDeviceRemovedEvent(_reset);
            _waiting = ThreadPool.RegisterWaitForSingleObject(_reset, (_, _) => tell(), null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public void Dispose()
        {
            _device.UnregisterDeviceRemoved(_registration);
            _waiting.Unregister(null);
            _device.Dispose();
            _reset.Dispose();
        }
    }
}
