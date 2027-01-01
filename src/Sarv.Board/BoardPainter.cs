using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Ink;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace Sarv.Board;

/// <summary>
/// Draws the board, its blocks and the student's strokes, on the screen and on the pages of an export alike. It belongs to
/// one graphics device, and only one thread uses it.
/// </summary>
/// <param name="isWorking">Whether the graphics card is still there. Without it, every block would seem to be at fault.</param>
internal sealed class BoardPainter(ID2D1Factory1 shapes, ID2D1DeviceContext1 context, Func<bool> isWorking) : IDisposable
{
    private const double DotsApart = 28;
    private const float DotSize = 1.3f;

    /// <summary>Further away, every other dot would be a grey mist.</summary>
    private const double FewerDotsBelow = 0.6;

    private static readonly TimeSpan Later = TimeSpan.FromDays(1);

    private readonly ID2D1StrokeStyle _round = shapes.CreateStrokeStyle(new StrokeStyleProperties1
    {
        StartCap = CapStyle.Round, EndCap = CapStyle.Round, LineJoin = LineJoin.Round,
    });

    private readonly Dictionary<string, ID2D1SolidColorBrush> _colours = [];
    private readonly Dictionary<string, (BoardBlock Block, SizeD Most, BlockInk? Ink)> _inks = [];
    private PenInk? _pen;
    private BlockMaker? _maker;
    private Chalk? _chalk;
    private ID2D1GeometryRealization? _dots;
    private (int Across, int Down) _dotCount;

    /// <summary>The frame round the block that the student has chosen last.</summary>
    private (SizeD Size, ID2D1PathGeometry Shape)? _frame;

    /// <summary>How many blocks it has ready for drawing.</summary>
    internal int Inks => _inks.Count;

    private PenInk Pen => _pen ??= new(shapes, context, _round);

    /// <returns>Null when the block cannot be drawn.</returns>
    [SuppressMessage("Design", "CA1031", Justification = "It is written down, and the other blocks are drawn.")]
    public BlockInk? InkOf(BoardBlock block, BoardLook look)
    {
        if (_chalk != look.Chalk)
        {
            ForgetInk();
            _maker = new(context, look.Chalk);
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
        catch (Exception e) when (e is not OutOfMemoryException && isWorking())
        {
            // There is nothing in it, or its picture cannot be read. One block must not stop the board.
            Trace.TraceWarning($"A block of the blackboard cannot be drawn: {e.Message}");
        }

        _inks[block.Id] = (block, look.Most, ink);
        return ink;
    }

    /// <summary>How large the block is. What was made for it is let go of again, for a picture is large.</summary>
    /// <returns>Null when the block cannot be drawn.</returns>
    public SizeD? SizeOf(BoardBlock block, BoardLook look)
    {
        var size = InkOf(block, look)?.Size;
        if (_inks.Remove(block.Id, out var made))
        {
            made.Ink?.Dispose();
        }

        return size;
    }

    /// <summary>Makes the ink that this frame needs, and lets go of what it does not.</summary>
    public void Prepare(BoardFrame frame)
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
            Pen.LetGoOfTrail();
        }
    }

    public void Dispose()
    {
        ForgetInk();
        _frame?.Shape.Dispose();
        _dots?.Dispose();
        _pen?.Dispose();
        foreach (var colour in _colours.Values)
        {
            colour.Dispose();
        }

        _round.Dispose();
    }

    /// <summary>Lets go of strokes that were taken back, or are on another board.</summary>
    public void ForgetStrokes(BoardFrame frame)
    {
        Pen.Keep(frame.Blocks.SelectMany(b => b.Block.Strokes).Concat(frame.Strokes).ToHashSet<PenStroke>(ReferenceEqualityComparer.Instance));
    }

    /// <summary>The board with its dots, and what the student drew beside the blocks.</summary>
    public void DrawBoard(BoardFrame frame)
    {
        context.Transform = Matrix3x2.Identity;
        context.Clear(new InkStyle(frame.Look.Chalk.Board, 1).Pen);
        DrawDots(frame);
        context.Transform = Transform(frame);
        DrawStrokes(frame.Strokes, frame.Look.Chalk);
    }

    public void DrawBlocks(BoardFrame frame, IEnumerable<ShownBlock> blocks)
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

            context.Transform = transform;
            if (shown.Wiped is { } wiped)
            {
                // The duster goes over it from left to right.
                const float away = 1000;
                var (left, top) = ((float)(shown.At.X + (ink.Size.Width * wiped)), (float)shown.At.Y);
                context.PushAxisAlignedClip(new(left, top - away, left + (float)ink.Size.Width + away, top + (float)ink.Size.Height + away), AntialiasMode.PerPrimitive);
                ink.Draw(context, shown.At, Later, 1, shown.Found);
                context.PopAxisAlignedClip();
            }
            else if (!shown.IsOpen)
            {
                ink.Draw(context, shown.At, shown.Since ?? Later, 1, shown.Found);
            }

            context.Transform = Matrix3x2.CreateTranslation((float)shown.At.X, (float)shown.At.Y) * transform;
            DrawStrokes(shown.Block.Strokes, frame.Look.Chalk);
        }
    }

    /// <summary>What the student does just now: the frame round the chosen block, and the trail of the pen.</summary>
    public void DrawHand(BoardFrame frame)
    {
        var transform = Transform(frame);
        if (frame.Chosen is { } chosen && frame.Blocks.FirstOrDefault(b => b.Block.Id == chosen) is { Block: not null } shown && _inks[chosen].Ink is { } ink)
        {
            // As thin in a closer view as from far away.
            const double thin = 1.5;
            context.Transform = Matrix3x2.CreateTranslation((float)shown.At.X, (float)shown.At.Y) * transform;
            context.DrawGeometry(Frame(ink.Size), Brush(frame.Look.Chalk.Student), (float)(thin / frame.Camera.Zoom), _round);
        }

        if (frame.Trail is { } trail)
        {
            context.Transform = Matrix3x2.CreateTranslation((float)trail.At.X, (float)trail.At.Y) * transform;
            Pen.Draw(trail, OfStudent(trail.Trail.Colour, frame.Look.Chalk));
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

        context.Transform = Matrix3x2.CreateScale(larger)
            * Matrix3x2.CreateTranslation((float)(left * apart), (float)(top * apart)) * Transform(frame);
        context.DrawGeometryRealization(_dots, Brush(frame.Look.Chalk.Dot));
    }

    /// <summary>All of them as one shape, which the graphics card draws in one go.</summary>
    private ID2D1GeometryRealization MakeDots(int across, int down)
    {
        const float exactness = 0.05f;
        var size = new Size(DotSize, DotSize);
        using var shape = shapes.CreatePathGeometry();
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

        return context.CreateFilledGeometryRealization(shape, exactness);
    }

    private void DrawStrokes(IReadOnlyList<PenStroke> strokes, Chalk chalk)
    {
        foreach (var stroke in strokes)
        {
            Pen.Draw(stroke, OfStudent(stroke.Colour, chalk));
        }
    }

    /// <summary>The student's own chalk changes with the board, or it could hardly be seen on the other one.</summary>
    private ID2D1SolidColorBrush OfStudent(string colour, Chalk chalk) =>
        Brush(colour == Chalk.Dark.Student || colour == Chalk.Light.Student ? chalk.Student : colour);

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
        var shape = shapes.CreatePathGeometry();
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
            _colours[colour] = brush = context.CreateSolidColorBrush(new InkStyle(colour, 1).Pen);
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
    }
}
