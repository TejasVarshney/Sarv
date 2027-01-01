using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Ink;
using Sarv.Windows;
using SharpGen.Runtime;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Win32;
using Windows.Win32.Foundation;
using AlphaMode = Vortice.DCommon.AlphaMode;

namespace Sarv.Board;

/// <summary>What the surface needs from the window it is in. Any thread may use it.</summary>
internal interface IPanel
{
    /// <summary>How many pixels WinUI takes for one of its units.</summary>
    double Scale { get; }

    /// <summary>Shows this swap chain from now on.</summary>
    void Attach(IDXGISwapChain1 swapChain);

    /// <summary>Shows none any more, or the last one would stay in memory.</summary>
    void Detach();

    /// <summary>Of the whole window.</summary>
    void SetOpacity(double opacity);
}

/// <summary>
/// Draws the board with Direct2D into a swap chain. Everything that is finished goes into a picture, so that while the
/// teacher writes, only the block being written is drawn.
/// </summary>
internal sealed class BoardSurface(IPanel panel) : IBoardSurface
{
    private Graphics? _graphics;

    public event Action? Lost;

    public Made? Make(BoardBlock block, BoardLook look) =>
        Safely(look, g => g.InkOf(block, look) is { } ink ? new Made(ink.Size, ink.Duration) : null);

    public void Render(BoardFrame frame) => Safely(frame.Look, g =>
    {
        g.Render(frame, panel);
        return true;
    });

    public void Reset()
    {
        _graphics?.Dispose();
        _graphics = null;
    }

    public void LetGo()
    {
        Reset();
        panel.Detach();
    }

    public void Dispose() => Reset();

    /// <summary>A reset can show itself in many words, so whatever Windows says, it is tried once more with a new device.</summary>
    private T Safely<T>(BoardLook look, Func<Graphics, T> use)
    {
        try
        {
            return use(For(look.Monitor));
        }
        catch (SharpGenException e)
        {
            Trace.TraceWarning($"The blackboard's graphics are made anew: {e.Message}");
            Reset();
        }

        try
        {
            return use(For(look.Monitor));
        }
        catch
        {
            Reset();
            throw;
        }
    }

    private Graphics For(MonitorInfo monitor)
    {
        // Another scaling changes nothing here: the ink is made of shapes, not of pixels.
        if (_graphics is { } known && known.Monitor.DeviceName == monitor.DeviceName
            && known.Monitor.Bounds.Width == monitor.Bounds.Width && known.Monitor.Bounds.Height == monitor.Bounds.Height)
        {
            return known;
        }

        Reset();
        _graphics = new(monitor, () => Lost?.Invoke());
        panel.Attach(_graphics.SwapChain);
        return _graphics;
    }

    /// <summary>Everything that lives on the graphics card.</summary>
    private sealed class Graphics : IDisposable
    {
        private const uint LongestWait = 100;

        private readonly Stack<IDisposable> _owned = new();
        private readonly IDXGISwapChain2 _swapChain;
        private readonly HANDLE _ready;
        private readonly ID2D1Factory1 _shapes;
        private readonly ID2D1DeviceContext1 _context;
        private readonly ID2D1Bitmap1 _screen;
        private readonly ID2D1Bitmap1 _finished;
        private readonly BoardPainter _painter;
        private double _panelScale;

        /// <summary>What <see cref="_finished"/> shows.</summary>
        private (BoardLook Look, Camera Camera, IReadOnlyList<PenStroke> Strokes, List<ShownBlock> Blocks)? _kept;

        public Graphics(MonitorInfo monitor, Action lost)
        {
            Monitor = monitor;
            try
            {
                var device = Own(MonitorGraphics.CreateDevice(monitor.DeviceName));
                Own(new ResetWatch(device, lost));
                var dxgiDevice = Own(device.QueryInterface<IDXGIDevice>());
                var (width, height) = ((int)monitor.Bounds.Width, (int)monitor.Bounds.Height);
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
                        AlphaMode = Vortice.DXGI.AlphaMode.Premultiplied,
                        Flags = SwapChainFlags.FrameLatencyWaitableObject,
                    });
                    _swapChain = Own(swapChain.QueryInterface<IDXGISwapChain2>());
                }

                _swapChain.MaximumFrameLatency = 1;
                _ready = new HANDLE(_swapChain.FrameLatencyWaitableObject);
                _shapes = Own(D2D1.D2D1CreateFactory<ID2D1Factory1>());
                using (var d2dDevice = _shapes.CreateDevice(dxgiDevice))
                {
                    using var context = d2dDevice.CreateDeviceContext(DeviceContextOptions.None);
                    _context = Own(context.QueryInterface<ID2D1DeviceContext1>());
                }

                // The letters lie on a picture that is drawn again elsewhere, where coloured edges would be wrong.
                _context.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;

                // 96 dpi makes one Direct2D unit exactly one physical pixel. The transform does all of the scaling.
                var format = new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied);
                using (var backBuffer = _swapChain.GetBuffer<IDXGISurface>(0))
                {
                    _screen = Own(_context.CreateBitmapFromDxgiSurface(
                        backBuffer, new BitmapProperties1(format, 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw)));
                }

                _finished = Own(_context.CreateBitmap(new SizeI(width, height), 0, 0, new BitmapProperties1(format, 96, 96, BitmapOptions.Target)));
                _painter = Own(new BoardPainter(_shapes, _context, () => device.DeviceRemovedReason.Success));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public MonitorInfo Monitor { get; }

        public IDXGISwapChain1 SwapChain => _swapChain;

        /// <returns>Null when the block cannot be drawn.</returns>
        public BlockInk? InkOf(BoardBlock block, BoardLook look) => _painter.InkOf(block, look);

        public void Render(BoardFrame frame, IPanel panel)
        {
            _painter.Prepare(frame);
            if (!frame.IsMoving)
            {
                KeepFinished(frame);
            }

            if (_panelScale != panel.Scale)
            {
                // WinUI counts in its own units, so without this it would enlarge every pixel.
                _panelScale = panel.Scale;
                _swapChain.MatrixTransform = Matrix3x2.CreateScale((float)(1 / _panelScale));
            }

            // Waiting for a free frame here, rather than after presenting, keeps the drawing current. A window that is
            // covered gets none, and then nobody sees how often it is drawn.
            PInvoke.WaitForSingleObject(_ready, LongestWait);
            Draw(_screen, () =>
            {
                if (frame.IsMoving)
                {
                    _painter.DrawBoard(frame);
                    _painter.DrawBlocks(frame, frame.Blocks);
                    _painter.DrawHand(frame);
                    return;
                }

                _context.Transform = Matrix3x2.Identity;
                _context.PrimitiveBlend = PrimitiveBlend.Copy;
                _context.DrawBitmap(_finished, 1, Vortice.Direct2D1.BitmapInterpolationMode.NearestNeighbor);
                _context.PrimitiveBlend = PrimitiveBlend.SourceOver;
                _painter.DrawBlocks(frame, frame.Blocks.Where(b => !b.IsSettled));
                _painter.DrawHand(frame);
            });
            _swapChain.Present(1, PresentFlags.None).CheckError();
            panel.SetOpacity(frame.Opacity);
        }

        public void Dispose()
        {
            if (_context is not null)
            {
                _context.Target = null;
            }

            while (_owned.TryPop(out var item))
            {
                if (item is ID3D11Device device)
                {
                    // Otherwise the driver keeps some of it for good.
                    using var graphics = device.QueryInterface<IDXGIDevice3>();
                    graphics.Trim();
                }

                item.Dispose();
            }

            if (_ready != default)
            {
                PInvoke.CloseHandle(_ready);
            }
        }

        /// <summary>Adds what was finished since the last frame, or draws everything again when something else changed.</summary>
        private void KeepFinished(BoardFrame frame)
        {
            var blocks = frame.Blocks.Where(b => b.IsSettled).ToList();
            if (_kept is { } kept && kept.Look == frame.Look && kept.Camera == frame.Camera && ReferenceEquals(kept.Strokes, frame.Strokes)
                && kept.Blocks.Count <= blocks.Count && kept.Blocks.SequenceEqual(blocks.Take(kept.Blocks.Count)))
            {
                if (kept.Blocks.Count < blocks.Count)
                {
                    Draw(_finished, () => _painter.DrawBlocks(frame, blocks.Skip(kept.Blocks.Count)));
                    _kept = kept with { Blocks = blocks };
                }

                return;
            }

            _painter.ForgetStrokes(frame);
            Draw(_finished, () =>
            {
                _painter.DrawBoard(frame);
                _painter.DrawBlocks(frame, blocks);
            });
            _kept = (frame.Look, frame.Camera, frame.Strokes, blocks);
        }

        private void Draw(ID2D1Bitmap1 on, Action draw)
        {
            _context.Target = on;
            _context.BeginDraw();
            try
            {
                draw();
            }
            catch
            {
                // Whatever Direct2D says about a picture that was broken off only hides why it was.
                _context.EndDraw();
                throw;
            }

            _context.EndDraw().CheckError();
        }

        private T Own<T>(T item) where T : IDisposable
        {
            _owned.Push(item);
            return item;
        }
    }
}
