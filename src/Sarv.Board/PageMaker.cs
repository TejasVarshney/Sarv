using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;
using Sarv.Windows;
using SharpGen.Runtime;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DCommon.AlphaMode;

namespace Sarv.Board;

/// <summary>
/// Draws a whole board page by page, as the student sees it, but without the screen. It has a graphics device of its own, so
/// the board can be used meanwhile.
/// </summary>
/// <remarks>
/// Blocks are never cut: a block belongs to the page that its middle is on, and that page grows when it reaches out of it.
/// What the student put above or below the pages gets a further page there. Pages with nothing on them are left out.
/// </remarks>
public static class PageMaker
{
    /// <summary>The space round what makes a page grow.</summary>
    private const double Spare = 32;

    /// <summary>In pixels. Graphics cards take at most twice as much, and something can lie very far away.</summary>
    private const double LongestSide = 8192;

    /// <param name="scale">How many pixels a unit of the board gets.</param>
    /// <returns>From the top to the bottom. Each is drawn only when it is asked for, because together they can be large.</returns>
    public static IEnumerable<PagePicture> Pages(BoardState board, Chalk chalk, double scale)
    {
        // A picture that is still looked for is said in words.
        var blocks = board.Blocks
            .Select(b => b is { Content: Picture wanted, Picture: null } ? b with { Content = new BoardText(BoardTextKind.Note, wanted.Caption) } : b).ToList();
        Canvas? canvas = null;
        try
        {
            var sizes = new Dictionary<string, SizeD>();
            foreach (var block in blocks)
            {
                // Each way to draw gives the same size.
                if (Safely(c => c.Painter.InkOf(block, LookOf(new(0, 0, 1, 1), 1))?.Size) is { } size)
                {
                    sizes[block.Id] = size;
                }
            }

            var drawn = blocks.Where(b => sizes.ContainsKey(b.Id)).ToList();
            var areas = BoardLayout.Place(drawn, b => sizes[b.Id], board.Page);
            foreach (var (area, on) in Split(drawn, areas, board))
            {
                var exact = Math.Min(scale, LongestSide / Math.Max(area.Width, area.Height));
                var look = LookOf(area, exact);
                var frame = new BoardFrame(
                    look, new(area.X, area.Y, 1), 1, 1, false, [.. on.Select(b => new ShownBlock(b, new(areas[b.Id].X, areas[b.Id].Y), null, false, 1, false, null))],
                    board.Strokes, null, null);
                yield return Safely(c => c.Draw(frame));
            }
        }
        finally
        {
            canvas?.Dispose();
        }

        BoardLook LookOf(RectD area, double exact) =>
            new(new("", new(0, 0, Math.Round(area.Width * exact), Math.Round(area.Height * exact)), exact, false), chalk, board.Page);

        // When Windows resets the graphics card, or there is none, Windows draws by itself. That only takes longer.
        T Safely<T>(Func<Canvas, T> use)
        {
            try
            {
                return use(canvas ??= new(isSoftware: false));
            }
            catch (Exception e) when (e is SharpGenException or InvalidOperationException && canvas is not { IsSoftware: true })
            {
                Trace.TraceWarning($"A board is exported without the graphics card: {e.Message}");
                canvas?.Dispose();
                canvas = new(isSoftware: true);
                return use(canvas);
            }
        }
    }

    /// <summary>The part of the board that each page shows, and the blocks on it.</summary>
    internal static IReadOnlyList<(RectD Area, IReadOnlyList<BoardBlock> Blocks)> Split(
        IReadOnlyList<BoardBlock> blocks, IReadOnlyDictionary<string, RectD> areas, BoardState board)
    {
        var (page, pages) = (board.Page, new SortedDictionary<int, (RectD Area, List<BoardBlock> Blocks)>());
        foreach (var block in blocks)
        {
            var area = block.Strokes.Where(s => s.Points.Count > 0).Aggregate(areas[block.Id], (all, s) => Around(all, AreaOf(s, areas[block.Id].X, areas[block.Id].Y)));
            var number = NumberOf(areas[block.Id].Y + (areas[block.Id].Height / 2));
            Grow(number, area);
            pages[number].Blocks.Add(block);
        }

        // A stroke beside the blocks can go over several pages. Each shows its part, as paper would that is glued together.
        foreach (var area in board.Strokes.Where(s => s.Points.Count > 0).Select(s => AreaOf(s, 0, 0)))
        {
            for (var number = NumberOf(area.Y); number <= NumberOf(area.Bottom); number++)
            {
                var (top, bottom) = (Math.Max(area.Y, number * page.Height), Math.Min(area.Bottom, (number + 1) * page.Height));
                Grow(number, new(area.X, top, area.Width, bottom - top), spare: 0);
            }
        }

        return [.. pages.Values.Select(p => (p.Area, (IReadOnlyList<BoardBlock>)p.Blocks))];

        int NumberOf(double y) => (int)Math.Floor(y / page.Height);

        void Grow(int number, RectD with, double spare = Spare)
        {
            if (!pages.TryGetValue(number, out var known))
            {
                // The columns are in the middle, as in the window.
                var left = BoardLayout.Margin + ((BoardLayout.ColumnsWidth(page) - page.Width) / 2);
                pages[number] = known = (new(left, number * page.Height, page.Width, page.Height), []);
            }

            // What has room stays as far from the edge as it is.
            if (known.Area.Intersect(with) != with)
            {
                pages[number] = known with { Area = Around(known.Area, with.Inflate(spare)) };
            }
        }
    }

    private static RectD AreaOf(PenStroke stroke, double left, double top)
    {
        var half = stroke.Width;
        var (x, y) = (stroke.Points.Min(p => p.X) + left - half, stroke.Points.Min(p => p.Y) + top - half);
        return new(x, y, stroke.Points.Max(p => p.X) + left + half - x, stroke.Points.Max(p => p.Y) + top + half - y);
    }

    private static RectD Around(RectD one, RectD other)
    {
        var (x, y) = (Math.Min(one.X, other.X), Math.Min(one.Y, other.Y));
        return new(x, y, Math.Max(one.Right, other.Right) - x, Math.Max(one.Bottom, other.Bottom) - y);
    }

    /// <summary>A graphics device without a window, and what draws with it.</summary>
    private sealed class Canvas : IDisposable
    {
        private static readonly PixelFormat Colours = new(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied);

        private readonly Stack<IDisposable> _owned = new();
        private readonly ID2D1DeviceContext1 _context;

        public Canvas(bool isSoftware)
        {
            IsSoftware = isSoftware;
            try
            {
                var device = Own(isSoftware ? Software() : MonitorGraphics.CreateDevice(Monitors.All().First(m => m.IsPrimary).DeviceName));
                var shapes = Own(D2D1.D2D1CreateFactory<ID2D1Factory1>());
                using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
                using var d2dDevice = shapes.CreateDevice(dxgiDevice);
                using var context = d2dDevice.CreateDeviceContext(DeviceContextOptions.None);
                _context = Own(context.QueryInterface<ID2D1DeviceContext1>());
                _context.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
                Painter = Own(new BoardPainter(shapes, _context, () => device.DeviceRemovedReason.Success));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool IsSoftware { get; }

        public BoardPainter Painter { get; }

        public PagePicture Draw(BoardFrame frame)
        {
            var size = new SizeI((int)frame.Look.Monitor.Bounds.Width, (int)frame.Look.Monitor.Bounds.Height);
            using var page = _context.CreateBitmap(size, 0, 0, new BitmapProperties1(Colours, 96, 96, BitmapOptions.Target));
            Painter.Prepare(frame);
            _context.Target = page;
            _context.BeginDraw();
            try
            {
                Painter.DrawBoard(frame);
                Painter.DrawBlocks(frame, frame.Blocks);
            }
            catch
            {
                // Whatever Direct2D says about a picture that was broken off only hides why it was.
                _context.EndDraw();
                throw;
            }

            _context.EndDraw().CheckError();
            _context.Target = null;

            // The graphics card keeps its pictures where the processor cannot read them.
            using var copy = _context.CreateBitmap(size, 0, 0, new BitmapProperties1(Colours, 96, 96, BitmapOptions.CpuRead | BitmapOptions.CannotDraw));
            copy.CopyFromBitmap(page);
            var pixels = new byte[size.Width * size.Height * 4];
            var from = copy.Map(MapOptions.Read);
            try
            {
                for (var y = 0; y < size.Height; y++)
                {
                    Marshal.Copy(from.Bits + (nint)(y * from.Pitch), pixels, y * size.Width * 4, size.Width * 4);
                }
            }
            finally
            {
                copy.Unmap();
            }

            return new(size.Width, size.Height, pixels);
        }

        public void Dispose()
        {
            while (_owned.TryPop(out var item))
            {
                item.Dispose();
            }
        }

        private static ID3D11Device Software()
        {
            D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, null!, out var device).CheckError();
            return device!;
        }

        private T Own<T>(T item) where T : IDisposable
        {
            _owned.Push(item);
            return item;
        }
    }
}
