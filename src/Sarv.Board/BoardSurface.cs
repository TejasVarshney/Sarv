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
        private const double DotsApart = 28;
        private const float DotSize = 1.3f;

        /// <summary>Further away, every other dot would be a grey mist.</summary>
        private const double FewerDotsBelow = 0.6;

        private const uint LongestWait = 100;

        private static readonly TimeSpan Later = TimeSpan.FromDays(1);

        private readonly Stack<IDisposable> _owned = new();
        private readonly IDXGISwapChain2 _swapChain;
        private readonly HANDLE _ready;
        private readonly ID2D1Factory1 _shapes;
        private readonly ID2D1DeviceContext1 _context;
        private readonly ID2D1Bitmap1 _screen;
        private readonly ID2D1Bitmap1 _finished;
        private readonly ID2D1StrokeStyle _round;
        private readonly Dictionary<string, ID2D1SolidColorBrush> _colours = [];
        private readonly Dictionary<string, (BoardBlock Block, SizeD Most, BlockInk? Ink)> _inks = [];
        private readonly PenInk _pen;
        private BlockMaker? _maker;
        private Chalk? _chalk;
        private ID2D1GeometryRealization? _dots;
        private (int Across, int Down) _dotCount;
        private double _panelScale;

        /// <summary>The frame round the block that the student has chosen last.</summary>
        private (SizeD Size, ID2D1PathGeometry Shape)? _frame;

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
                _round = Own(_shapes.CreateStrokeStyle(new StrokeStyleProperties1
                {
                    StartCap = CapStyle.Round, EndCap = CapStyle.Round, LineJoin = LineJoin.Round,
                }));
                _pen = Own(new PenInk(_shapes, _context, _round));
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
        [SuppressMessage("Design", "CA1031", Justification = "It is written down, and the other blocks are drawn.")]
        public BlockInk? InkOf(BoardBlock block, BoardLook look)
        {
            if (_chalk != look.Chalk)
            {
                ForgetInk();
                _maker = new(_context, look.Chalk);
                _chalk = look.Chalk;
            }

            if (_inks.TryGetValue(block.Id, out var known))
            {
                if (BoardLook.IsSameInk(known.Block, block) && known.Most == look.Most)
                {
                    return known.Ink;
                }

                known.Ink?.Dispose();
                _inks.Remove(block.Id);
            }

            BlockInk? ink = null;
            try
            {
                ink = _maker!.Make(block, look.Most.Width, look.Most.Height);
            }
            catch (Exception e) when (e is not OutOfMemoryException && IsWorking)
            {
                // There is nothing in it, or its picture cannot be read. One block must not stop the board.
                Trace.TraceWarning($"A block of the blackboard cannot be drawn: {e.Message}");
            }

            _inks[block.Id] = (block, look.Most, ink);
            return ink;
        }

        public void Render(BoardFrame frame, IPanel panel)
        {
            foreach (var gone in _inks.Keys.Except(frame.Blocks.Select(b => b.Block.Id)).ToList())
            {
                _inks[gone].Ink?.Dispose();
                _inks.Remove(gone);
            }

            foreach (var block in frame.Blocks)
            {
                InkOf(block.Block, frame.Look);
            }

            if (frame.Trail is null)
            {
                _pen.LetGoOfTrail();
            }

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
                    DrawBoard(frame);
                    DrawBlocks(frame, frame.Blocks);
                    DrawHand(frame);
                    return;
                }

                _context.Transform = Matrix3x2.Identity;
                _context.PrimitiveBlend = PrimitiveBlend.Copy;
                _context.DrawBitmap(_finished, 1, Vortice.Direct2D1.BitmapInterpolationMode.NearestNeighbor);
                _context.PrimitiveBlend = PrimitiveBlend.SourceOver;
                DrawBlocks(frame, frame.Blocks.Where(b => !b.IsSettled));
                DrawHand(frame);
            });
            _swapChain.Present(1, PresentFlags.None).CheckError();
            panel.SetOpacity(frame.Opacity);
        }

        public void Dispose()
        {
            ForgetInk();
            _frame?.Shape.Dispose();
            _dots?.Dispose();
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

        private bool IsWorking
        {
            get
            {
                using var device = _swapChain.GetDevice<Vortice.Direct3D11.ID3D11Device>();
                return device.DeviceRemovedReason.Success;
            }
        }

        private static Matrix3x2 Transform(BoardFrame frame)
        {
            var monitor = frame.Look.Monitor;
            var middle = new Vector2((float)monitor.Bounds.Width / 2, (float)monitor.Bounds.Height / 2);
            return Matrix3x2.CreateTranslation((float)-frame.Camera.X, (float)-frame.Camera.Y)
                * Matrix3x2.CreateScale((float)(frame.Camera.Zoom * monitor.Scale))
                * Matrix3x2.CreateScale((float)frame.Settling, middle);
        }

        /// <summary>The part of the board that is in the window.</summary>
        private static RectD InSight(BoardFrame frame)
        {
            var (camera, monitor) = (frame.Camera, frame.Look.Monitor);
            var all = new RectD(camera.X, camera.Y, monitor.Bounds.Width / monitor.Scale / camera.Zoom, monitor.Bounds.Height / monitor.Scale / camera.Zoom);

            // While it settles, a little more is seen.
            return all.Inflate(all.Width * (1 - frame.Settling));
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
                    Draw(_finished, () => DrawBlocks(frame, blocks.Skip(kept.Blocks.Count)));
                    _kept = kept with { Blocks = blocks };
                }

                return;
            }

            ForgetStrokes(frame);
            Draw(_finished, () =>
            {
                DrawBoard(frame);
                DrawBlocks(frame, blocks);
            });
            _kept = (frame.Look, frame.Camera, frame.Strokes, blocks);
        }

        /// <summary>Lets go of strokes that were taken back, or are on another board.</summary>
        private void ForgetStrokes(BoardFrame frame)
        {
            _pen.Keep(frame.Blocks.SelectMany(b => b.Block.Strokes).Concat(frame.Strokes).ToHashSet<PenStroke>(ReferenceEqualityComparer.Instance));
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

        /// <summary>The board with its dots, and what the student drew beside the blocks.</summary>
        private void DrawBoard(BoardFrame frame)
        {
            _context.Transform = Matrix3x2.Identity;
            _context.Clear(new InkStyle(frame.Look.Chalk.Board, 1).Pen);
            DrawDots(frame);
            _context.Transform = Transform(frame);
            DrawStrokes(frame.Strokes, frame.Look.Chalk);
        }

        private void DrawDots(BoardFrame frame)
        {
            // The same dots at twice the distance, so that the others just go.
            var larger = frame.Camera.Zoom < FewerDotsBelow ? 2 : 1;
            var (apart, sight) = (DotsApart * larger, InSight(frame));
            var (left, top) = (Math.Floor(sight.X / apart), Math.Floor(sight.Y / apart));
            var (across, down) = ((int)(Math.Ceiling(sight.Right / apart) - left), (int)(Math.Ceiling(sight.Bottom / apart) - top));
            if (_dots is null || across > _dotCount.Across || down > _dotCount.Down)
            {
                // Some more, so that zooming out does not need new ones in every frame.
                _dotCount = (Math.Max(across, _dotCount.Across) + 12, Math.Max(down, _dotCount.Down) + 8);
                _dots?.Dispose();
                _dots = null;
                _dots = MakeDots(_dotCount.Across, _dotCount.Down);
            }

            _context.Transform = Matrix3x2.CreateScale(larger)
                * Matrix3x2.CreateTranslation((float)(left * apart), (float)(top * apart)) * Transform(frame);
            _context.DrawGeometryRealization(_dots, Brush(frame.Look.Chalk.Dot));
        }

        /// <summary>All of them as one shape, which the graphics card draws in one go.</summary>
        private ID2D1GeometryRealization MakeDots(int across, int down)
        {
            const float exactness = 0.05f;
            var size = new Size(DotSize, DotSize);
            using var shape = _shapes.CreatePathGeometry();
            using (var sink = shape.Open())
            {
                for (var y = 0; y < down; y++)
                {
                    for (var x = 0; x < across; x++)
                    {
                        var middle = new Vector2((float)((x + 0.5) * DotsApart), (float)((y + 0.5) * DotsApart));
                        var side = new Vector2(DotSize, 0);
                        sink.BeginFigure(middle - side, FigureBegin.Filled);
                        sink.AddArc(new ArcSegment(middle + side, size, 0, SweepDirection.Clockwise, ArcSize.Small));
                        sink.AddArc(new ArcSegment(middle - side, size, 0, SweepDirection.Clockwise, ArcSize.Small));
                        sink.EndFigure(FigureEnd.Closed);
                    }
                }

                sink.Close();
            }

            return _context.CreateFilledGeometryRealization(shape, exactness);
        }

        private void DrawBlocks(BoardFrame frame, IEnumerable<ShownBlock> blocks)
        {
            var (transform, sight) = (Transform(frame), InSight(frame));
            foreach (var shown in blocks)
            {
                if (_inks[shown.Block.Id].Ink is not { } ink)
                {
                    continue;
                }

                // The student's strokes can reach out of the block.
                if (shown.Block.Strokes.Count == 0 && new RectD(shown.At.X, shown.At.Y, ink.Size.Width, ink.Size.Height).Intersect(sight).Width <= 0)
                {
                    continue;
                }

                _context.Transform = transform;
                if (shown.Wiped is { } wiped)
                {
                    // The duster goes over it from left to right.
                    const float away = 1000;
                    var (left, top) = ((float)(shown.At.X + (ink.Size.Width * wiped)), (float)shown.At.Y);
                    _context.PushAxisAlignedClip(new(left, top - away, left + (float)ink.Size.Width + away, top + (float)ink.Size.Height + away), AntialiasMode.PerPrimitive);
                    ink.Draw(_context, shown.At, Later, 1, shown.Found);
                    _context.PopAxisAlignedClip();
                }
                else if (!shown.IsOpen)
                {
                    ink.Draw(_context, shown.At, shown.Since ?? Later, 1, shown.Found);
                }

                _context.Transform = Matrix3x2.CreateTranslation((float)shown.At.X, (float)shown.At.Y) * transform;
                DrawStrokes(shown.Block.Strokes, frame.Look.Chalk);
            }
        }

        private void DrawStrokes(IReadOnlyList<PenStroke> strokes, Chalk chalk)
        {
            foreach (var stroke in strokes)
            {
                _pen.Draw(stroke, OfStudent(stroke.Colour, chalk));
            }
        }

        /// <summary>The student's own chalk changes with the board, or it could hardly be seen on the other one.</summary>
        private ID2D1SolidColorBrush OfStudent(string colour, Chalk chalk) =>
            Brush(colour == Chalk.Dark.Student || colour == Chalk.Light.Student ? chalk.Student : colour);

        /// <summary>What the student does just now: the frame round the chosen block, and the trail of the pen.</summary>
        private void DrawHand(BoardFrame frame)
        {
            var transform = Transform(frame);
            if (frame.Chosen is { } chosen && frame.Blocks.FirstOrDefault(b => b.Block.Id == chosen) is { Block: not null } shown && _inks[chosen].Ink is { } ink)
            {
                // As thin in a closer view as from far away.
                const double thin = 1.5;
                _context.Transform = Matrix3x2.CreateTranslation((float)shown.At.X, (float)shown.At.Y) * transform;
                _context.DrawGeometry(Frame(ink.Size), Brush(frame.Look.Chalk.Student), (float)(thin / frame.Camera.Zoom), _round);
            }

            if (frame.Trail is { } trail)
            {
                _context.Transform = Matrix3x2.CreateTranslation((float)trail.At.X, (float)trail.At.Y) * transform;
                _pen.Draw(trail, OfStudent(trail.Trail.Colour, frame.Look.Chalk));
            }
        }

        /// <summary>Four strokes of a quick hand, which run a little over the corners.</summary>
        private ID2D1PathGeometry Frame(SizeD size)
        {
            if (_frame is { } known && known.Size == size)
            {
                return known.Shape;
            }

            const float away = 9, over = 5, bend = 2.2f;
            _frame?.Shape.Dispose();
            _frame = null;
            var (left, top, right, bottom) = (-away, -away, (float)size.Width + away, (float)size.Height + away);
            var shape = _shapes.CreatePathGeometry();
            using (var sink = shape.Open())
            {
                Side(new(left - over, top + 1), new(right + (over * 0.4f), top - 1), new(0, -bend));
                Side(new(right - 1, top - over), new(right + 1, bottom + (over * 0.6f)), new(bend * 0.8f, 0));
                Side(new(right + over, bottom - 0.5f), new(left - (over * 0.5f), bottom + 1), new(0, bend));
                Side(new(left + 0.5f, bottom + over), new(left - 0.5f, top - (over * 0.3f)), new(-bend * 0.6f, 0));
                sink.Close();

                void Side(Vector2 from, Vector2 to, Vector2 outwards)
                {
                    sink.BeginFigure(from, FigureBegin.Hollow);
                    sink.AddBezier(new BezierSegment
                    {
                        Point1 = Vector2.Lerp(from, to, 0.3f) + outwards, Point2 = Vector2.Lerp(from, to, 0.7f) - (outwards * 0.5f), Point3 = to,
                    });
                    sink.EndFigure(FigureEnd.Open);
                }
            }

            _frame = (size, shape);
            return shape;
        }

        private ID2D1SolidColorBrush Brush(string colour)
        {
            if (!_colours.TryGetValue(colour, out var brush))
            {
                _colours[colour] = brush = Own(_context.CreateSolidColorBrush(new InkStyle(colour, 1).Pen));
            }

            return brush;
        }

        private void ForgetInk()
        {
            foreach (var (_, _, ink) in _inks.Values)
            {
                ink?.Dispose();
            }

            _inks.Clear();
            _maker?.Dispose();
            _maker = null;
            _chalk = null;
            _kept = null;
        }

        private T Own<T>(T item) where T : IDisposable
        {
            _owned.Push(item);
            return item;
        }
    }
}
