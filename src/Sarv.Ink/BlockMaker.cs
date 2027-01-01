using System.Numerics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Vortice.Direct2D1;
using Box = Sarv.Core.Script.Box;

namespace Sarv.Ink;

/// <param name="Left">From the left edge of the block to its letters.</param>
/// <param name="Top">From its upper edge to the first line.</param>
/// <param name="Size">Of the letters.</param>
/// <param name="Width">The room for a line. A longer text goes on in the next.</param>
public readonly record struct TextPlace(double Left, double Top, double Size, double Width);

/// <summary>
/// Turns blocks of a blackboard into ink. Use one for each graphics device, and make a new one when that changes. All
/// that a block needs is made here, so that drawing it is quick.
/// </summary>
public sealed class BlockMaker(ID2D1DeviceContext context, Chalk chalk) : IDisposable
{
    /// <summary>Slanted letters and wavering lines reach out of their place a little.</summary>
    private const double Edge = 4;

    // How thick the pen is, as the scale of an InkStyle.
    private const double Pen = 0.6;
    private const double FinePen = 0.4;
    private const float Faint = 0.4f;

    private const double HeadingSize = 38;
    private const double NoteSize = 24, NoteIndent = 26;
    private const double FactSize = 25, FactAcross = 18, FactDown = 9, FactLine = 6;
    private const double TermSize = 26;
    private const double StepSize = 24, StepIndent = 44, StepTop = 2;

    private readonly ID2D1DeviceContext1 _context = context.QueryInterface<ID2D1DeviceContext1>();

    // One for each colour.
    private readonly Dictionary<string, InkRenderer> _pens = [];

    private Chalk Chalk => chalk;

    /// <summary>How many texts and shapes are kept for blocks that are not disposed.</summary>
    internal int Kept => _pens.Values.Sum(p => p.Prepared);

    /// <summary>
    /// Reads the font for formulas, which takes longer than a formula should. It needs no graphics card, and any thread may
    /// do it.
    /// </summary>
    public static void GetReady() => _ = new FormulaInk(@"\frac{a}{b}", 32);

    /// <summary>Where a text box over the block has to be. Null for a block that is more than its words.</summary>
    /// <param name="width">As for <see cref="Make"/>.</param>
    public static TextPlace? TextOf(ScriptCommand content, double width = BoardLayout.Column)
    {
        var inner = width - (2 * Edge);
        return content switch
        {
            BoardText { Kind: BoardTextKind.Heading } => new(Edge, 0, HeadingSize, inner),
            BoardText { Kind: BoardTextKind.Fact } => new(Edge + FactAcross, FactLine + FactDown, FactSize, inner - (2 * FactAcross)),
            BoardText => new(Edge + NoteIndent, 0, NoteSize, inner - NoteIndent),
            Definition => new(Edge, 0, TermSize, inner),
            Steps => new(Edge + StepIndent, StepTop, StepSize, inner - StepIndent),
            _ => null,
        };
    }

    /// <summary>
    /// The same block always gives the same ink. One that has no place in the width or the height is made smaller as a
    /// whole.
    /// </summary>
    /// <exception cref="ArgumentException">There is nothing in the block that could be drawn.</exception>
    /// <remarks>A picture that cannot be read, or a lost graphics device, gives the exception of Windows.</remarks>
    public BlockInk Make(BoardBlock block, double width, double mostHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mostHeight);
        var page = Fill(block, width, mostHeight);
        try
        {
            if (page.Size.Height > mostHeight && block.Content is not (Sketch or Picture))
            {
                // Smaller letters leave room for more of them in a line, so half of the way is often enough.
                var smaller = Math.Sqrt(mostHeight / page.Size.Height);
                page.Dispose();
                page = Fill(block, width / smaller, mostHeight / smaller);
            }

            var size = page.Size;
            var scale = Math.Min(1, Math.Min(width / size.Width, mostHeight / size.Height));
            return new(page.Parts, new(Math.Min(width, size.Width * scale), Math.Min(mostHeight, size.Height * scale)), scale, page.Clip);
        }
        catch
        {
            page.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (var pen in _pens.Values)
        {
            pen.Dispose();
        }

        _pens.Clear();
        _context.Dispose();
    }

    private Page Fill(BoardBlock block, double width, double mostHeight)
    {
        var page = new Page(this, block, width);
        try
        {
            switch (block.Content)
            {
                case BoardText { Kind: BoardTextKind.Heading } heading:
                    Heading(page, heading.Text);
                    break;
                case BoardText { Kind: BoardTextKind.Fact } fact:
                    Fact(page, fact.Text);
                    break;
                case BoardText note:
                    Note(page, note.Text);
                    break;
                case Definition definition:
                    Define(page, definition);
                    break;
                case Formula formula:
                    Write(page, formula);
                    break;
                case Table table:
                    Draw(page, table);
                    break;
                case Steps steps:
                    Write(page, steps);
                    break;
                case Sketch sketch:
                    Draw(page, sketch, mostHeight);
                    break;
                case Picture picture:
                    Show(page, picture, block.Picture, mostHeight);
                    break;
                default:
                    break;
            }

            return page.Parts.Count > 0
                ? page
                : throw new ArgumentException($"There is nothing to draw in block {block.Id}, a {block.Content.GetType().Name}.", nameof(block));
        }
        catch
        {
            page.Dispose();
            throw;
        }
    }

    private void Heading(Page page, string text)
    {
        if (page.Text(text, chalk.Heading, HeadingSize, page.Inner) is { } heading)
        {
            page.Put(heading, Edge, 0);
            var y = heading.Area.Height + 2;
            page.Line(new(Edge, y), new(Edge + heading.Area.Width, y), chalk.Heading, Pen);
        }
    }

    private void Note(Page page, string text)
    {
        if (page.Text(text, chalk.Text, NoteSize, page.Inner - NoteIndent) is { } note)
        {
            var y = Middle(NoteSize);
            page.Line(new(Edge, y), new(Edge + 13, y), chalk.Heading, Pen);
            page.Put(note, Edge + NoteIndent, 0);
        }
    }

    private void Fact(Page page, string text)
    {
        if (page.Text(text, chalk.Fact, FactSize, page.Inner - (2 * FactAcross)) is { } fact)
        {
            page.Put(fact, Edge + FactAcross, FactLine + FactDown);
            page.Shape(new Box(new(Edge, FactLine, fact.Area.Width + (2 * FactAcross), fact.Area.Height + (2 * FactDown)), false, null, null), chalk.Fact, Pen);
        }
    }

    private void Define(Page page, Definition definition)
    {
        const double indent = 26;
        if (page.Text(definition.Term, chalk.Term, TermSize, page.Inner) is { } term)
        {
            page.Put(term, Edge, 0);
        }

        if (page.Text(definition.Meaning, chalk.Text, 24, page.Inner - indent) is { } meaning)
        {
            page.Put(meaning, Edge + indent, page.Bottom);
        }
    }

    private void Write(Page page, Formula formula)
    {
        const double size = 32, above = 6;
        var ink = new FormulaInk(formula.Latex, size);
        BlockPart? part = ink.IsTypeset
            ? page.Own(new FormulaPart(_context, ink, page.Style(chalk.Formula, 1), page.Inner))
            : page.Text(ink.AsText, chalk.Formula, size, page.Inner);
        if (part is not null)
        {
            page.PutInMiddle(part, ink.IsTypeset ? above : 0);
        }

        if (page.Text(formula.Note, chalk.Text, 20, page.Inner) is { } note)
        {
            page.PutInMiddle(note, page.Bottom + (ink.IsTypeset ? 10 : 0));
        }
    }

    private void Write(Page page, Steps steps)
    {
        const double radius = 14, between = 8;
        var y = StepTop;
        for (var i = 0; i < steps.Items.Count; i++)
        {
            var middle = new Pt(Edge + radius + 1, y + Middle(StepSize));
            page.Number(i + 1, middle, radius);
            var item = page.Text(steps.Items[i], chalk.Text, StepSize, page.Inner - StepIndent);
            if (item is not null)
            {
                page.Put(item, Edge + StepIndent, y);
            }

            y = Math.Max(y + (item?.Area.Height ?? 0), middle.Y + radius) + between;
        }
    }

    private void Draw(Page page, Table table)
    {
        const double size = 21, across = 12, down = 3;

        // A table with words that do not fit is made wider than its column, and then shrunk as a whole.
        const double mostWider = 1.7;
        var rows = table.Rows.Prepend(table.Columns).ToList();
        var count = rows.Max(r => r.Count);
        var needs = Enumerable.Range(0, count).Select(c => rows.Where(r => c < r.Count).Select(r => Page.Measure(r[c], size)).ToList())
            .Select(cells => (Least: cells.Max(c => c.Least), All: cells.Max(c => c.All))).ToList();
        var (least, all) = (needs.Sum(n => n.Least), needs.Sum(n => n.All));
        var room = page.Inner - (2 * across * count);
        room = Math.Clamp(least, room, Math.Max(room, (page.Inner * mostWider) - (2 * across * count)));
        if (count == 0 || all == 0 || room <= 0)
        {
            return;
        }

        var share = all > least ? Math.Clamp((room - least) / (all - least), 0, 1) : 1;
        double[] widths = [.. needs.Select(n => least > room ? n.Least * room / least : n.Least + ((n.All - n.Least) * share))];
        double[] lefts = [.. Enumerable.Range(0, count + 1).Select(c => Edge + widths.Take(c).Sum(w => w + (2 * across)))];

        var hasHead = table.Columns.Any(c => !string.IsNullOrWhiteSpace(c));
        var cells = rows.Skip(hasHead ? 0 : 1).Select((row, r) =>
            row.Select((text, c) => page.Text(text, r == 0 && hasHead ? chalk.Heading : chalk.Text, size, widths[c])).ToList()).ToList();
        double[] heights = [.. cells.Select(row => row.Max(c => c?.Area.Height) ?? 0)];
        var bottom = heights.Sum(h => h + (2 * down));

        var y = 0.0;
        for (var r = 0; r < cells.Count; r++)
        {
            for (var c = 0; c < cells[r].Count; c++)
            {
                if (cells[r][c] is { } cell)
                {
                    page.Put(cell, lefts[c] + across, y + down);
                }
            }

            y += heights[r] + (2 * down);
            var isHead = r == 0 && hasHead;
            if (r < cells.Count - 1 || isHead)
            {
                page.Line(new(Edge, y), new(lefts[^1], y), isHead ? chalk.Heading : chalk.Text, isHead ? Pen : FinePen, isHead ? 1 : Faint);
            }

            for (var c = 1; r == 0 && c < count; c++)
            {
                page.Line(new(lefts[c], 2), new(lefts[c], bottom), chalk.Text, FinePen, Faint);
            }
        }
    }

    private void Draw(Page page, Sketch sketch, double mostHeight)
    {
        // Where the AI put things counts in the sketch's own size, as in a picture of the screen.
        var (across, down) = ((int)Math.Clamp(sketch.Width, 1, 1e6), (int)Math.Clamp(sketch.Height, 1, 1e6));
        var scale = Math.Min(page.Inner / across, (mostHeight - (2 * Edge)) / down);
        var area = new RectD(0, 0, across * scale, down * scale);
        var map = new PixelMap(area, across, down);
        var pen = page.Style(chalk.Text, Math.Clamp(scale, 0.5, 0.8));

        // Text below 15 is hard to read. What reaches over the edge can still shrink the whole a little.
        var words = page.Style(chalk.Term, pen.Scale) with { TextSize = Math.Clamp(26 * scale, 17.5, 24), LineWidth = area.Width };

        // A line can waver towards its words, which then must not touch it. Otherwise they would go to a worse side.
        const double apart = 1.5;

        // The words of a shape at the edge need room beside it.
        var room = area with { Y = -2 * words.TextSize, Height = area.Height + (4 * words.TextSize) };
        var commands = sketch.Commands.Select(map.ToScreen).OfType<ScriptCommand>().ToList();
        var shapes = commands.Select(c => Unnamed(c) is { } shape ? page.Ink(shape, pen) : null).ToList();
        var taken = shapes.OfType<InkPart>().SelectMany(Lines).ToList();

        // What has a place of its own comes first, so that the others can keep clear of it.
        var names = new InkPart?[commands.Count];
        foreach (var i in Enumerable.Range(0, commands.Count).OrderBy(i => commands[i] is WrittenText or PointedLabel ? 0 : 1))
        {
            if (Name(commands[i]) is { } name && !string.IsNullOrWhiteSpace(name))
            {
                var size = Page.Measure(name, words);
                var place = LabelPlacer.Place(commands[i], size, room, taken, apart);
                var at = new Pt(place.X, place.Y);
                names[i] = page.Ink(commands[i] is PointedLabel pointed ? pointed with { At = at } : new WrittenText(name, at), words);
                taken.AddRange(names[i]!.Ink.Pieces(null).Select(p => p.Inflate(3)));
            }
        }

        for (var i = 0; i < commands.Count; i++)
        {
            foreach (var part in new[] { shapes[i], names[i] }.OfType<InkPart>())
            {
                page.Put(part, 0, 0);
            }
        }

        // A round line may waver over the edge, but nothing may lie on the next block.
        page.Frame(area, room.Inflate(area.Width * 0.03));

        static string? Name(ScriptCommand command) => command switch
        {
            Circle c => c.Label,
            Box b => b.Label,
            Polyline p => p.Label,
            WrittenText t => t.Text,
            PointedLabel l => l.Text,
            _ => null,
        };

        static ScriptCommand? Unnamed(ScriptCommand command) => command switch
        {
            Circle c => c with { Label = null },
            Box b => b with { Label = null },
            Polyline { Points.Count: > 1 } p => p with { Label = null },
            Underline => command,
            _ => null,
        };

        // There is room inside a large shape, but not in a small one.
        IEnumerable<RectD> Lines(InkPart shape) =>
            Math.Min(shape.Area.Width, shape.Area.Height) < 5 * words.TextSize && shape.Ink.Strokes.Count == 1
                ? [shape.Area]
                : shape.Ink.Pieces(null).Select(p => p.Inflate(1));
    }

    private void Show(Page page, Picture picture, PictureData? found, double mostHeight)
    {
        const double captionSize = 20, creditSize = 13, line = 3;

        // Nobody knows the shape before the picture is there. Most fit into this, and then nothing has to move.
        const double shape = 3 / 4.0;
        const double mostEmpty = 0.15;
        const double mostLarger = 2;
        const float faint = 0.7f;
        var below = page.Text(picture.Caption, chalk.Text, captionSize, page.Inner);
        var creditHeight = string.IsNullOrWhiteSpace(found?.Credit)
            ? Page.Measure("A", creditSize).Height
            : Page.Measure(found.Credit.Trim(), page.Style(chalk.Text, Pen) with { TextSize = creditSize, LineWidth = page.Inner }).Y;
        var width = page.Inner - (2 * line);
        var height = Math.Min(width * shape, Math.Max(60, mostHeight - (below?.Area.Height ?? 0) - creditHeight - 20));
        var place = new RectD(Edge + line, Edge + line, width, height);
        var (whole, empty) = (height, page.Ink(Frame(place), page.Style(chalk.Text, FinePen), faint, isStandIn: found is not null));
        page.Put(empty, 0, 0);
        if (found is not null)
        {
            var part = page.Own(new PicturePart(_context, found.Png, (w, h) =>
            {
                var scale = Math.Min(mostLarger, Math.Min(width / w, height / h));
                var (fitWidth, fitHeight) = (w * scale, h * scale);
                if (fitWidth > width - 1 && fitHeight < height * (1 - mostEmpty))
                {
                    height = fitHeight;
                }

                return place = new(Edge + line + ((width - fitWidth) / 2), Edge + line + ((height - fitHeight) / 2), fitWidth, fitHeight);
            }));
            page.Put(part, 0, 0);
            page.Put(page.Ink(Frame(place), page.Style(chalk.Text, FinePen), faint, isFound: true), 0, 0);
        }

        var bottom = Edge + line + height + line + 4;
        if (below is not null)
        {
            page.PutInMiddle(below, bottom);
            below.Before = new(below.At.X, (float)(bottom + whole - height));
            bottom += below.Area.Height;
        }

        if (page.Text(found?.Credit, chalk.Text, creditSize, page.Inner, faint, isFound: true) is { } credit)
        {
            page.PutInMiddle(credit, bottom);
        }

        page.Frame(new(Edge, 0, page.Inner, bottom + creditHeight), null);

        static Box Frame(RectD place) => new(place.Inflate(line / 2), false, null, null);
    }

    private static double Middle(double textSize) => textSize * Handwriting.Shared.MiddleOfLine;

    private InkRenderer PenOf(string colour)
    {
        if (!_pens.TryGetValue(colour, out var pen))
        {
            _pens[colour] = pen = new(_context, new InkStyle(colour, 1));
        }

        return pen;
    }

    /// <summary>A block while it is being put together. Its parts are drawn in the order in which they are put.</summary>
    private sealed class Page(BlockMaker maker, BoardBlock block, double width) : IDisposable
    {
        private readonly int _seed = block.Id.Aggregate(17, (sum, c) => unchecked((sum * 31) + c));
        private readonly List<BlockPart> _made = [];
        private TimeSpan _clock;
        private double _right;
        private bool _isWide;

        public List<BlockPart> Parts { get; } = [];

        public RectD? Clip { get; private set; }

        /// <summary>The width without the edges.</summary>
        public double Inner { get; } = Math.Max(1, width - (2 * Edge));

        public double Bottom { get; private set; }

        /// <summary>A line that wavers into the edge is no reason to shrink the block.</summary>
        public SizeD Size => new(_right <= width && (_isWide || _right + Edge > width) ? width : Math.Ceiling(_right + Edge), Math.Ceiling(Bottom + 2));

        public static (double Least, double All, double Height) Measure(string text, double size)
        {
            using var layout = Handwriting.Shared.Layout(text, size, 100_000);

            // Without the 1, rounding could break a line that fits exactly.
            return (Math.Ceiling(layout.DetermineMinWidth()) + 1, Math.Ceiling(layout.Metrics.Width) + 1, layout.Metrics.Height);
        }

        public static Vector2 Measure(string text, InkStyle style)
        {
            using var layout = Handwriting.Shared.Layout(text, style.TextSize, style.LineWidth);
            return new(layout.Metrics.Width, layout.Metrics.Height);
        }

        /// <summary>What a student writes has one colour.</summary>
        public InkStyle Style(string colour, double pen) => new(block.By == Writer.Student ? maker.Chalk.Student : colour, pen);

        /// <summary>Takes care of a part that is not put yet.</summary>
        public T Own<T>(T part) where T : BlockPart
        {
            _made.Add(part);
            return part;
        }

        /// <summary>Null when there is nothing to write.</summary>
        public InkPart? Text(string? text, string colour, double size, double lineWidth, float strength = 1, bool isFound = false) => string.IsNullOrWhiteSpace(text)
            ? null
            : Ink(new WrittenText(text.Trim(), default), Style(colour, Pen) with { TextSize = size, LineWidth = Math.Max(1, lineWidth) }, strength, isFound: isFound);

        public InkPart Ink(
            ScriptCommand command, InkStyle style, float strength = 1, Func<Vector2, Vector2>? labelAt = null, bool isFound = false, bool isStandIn = false) =>
            Own(new InkPart(maker.PenOf(style.Colour), command, unchecked(_seed + (_made.Count * 7919)), style, labelAt)
            {
                Strength = strength, IsFound = isFound, IsStandIn = isStandIn,
            });

        public void Shape(ScriptCommand command, string colour, double pen, float strength = 1) => Put(Ink(command, Style(colour, pen), strength), 0, 0);

        public void Line(Pt from, Pt to, string colour, double pen, float strength = 1) => Shape(new Underline(from, to, null), colour, pen, strength);

        /// <summary>A number in a circle.</summary>
        public void Number(int number, Pt middle, double radius)
        {
            var size = number < 10 ? 18 : 16;
            Put(
                Ink(new Circle(middle, radius, radius, $"{number}", null), Style(maker.Chalk.Heading, 0.45) with { TextSize = size }, 1,
                    text => new((float)middle.X - (text.X / 2), (float)(middle.Y - Middle(size)))),
                0, 0);
        }

        public void PutInMiddle(BlockPart part, double y)
        {
            Put(part, Edge + ((Inner - part.Area.Width) / 2), y);
            _isWide = true;
        }

        public void Put(BlockPart part, double x, double y)
        {
            part.At = new((float)x, (float)y);
            part.Start = _clock;
            _clock += part.IsFound ? default : part.Duration;
            Parts.Add(part);
            _right = Math.Max(_right, x + part.Area.Right);
            Bottom = Math.Max(Bottom, y + part.Area.Bottom);
        }

        /// <summary>Makes the page as large as this area and everything that reaches out of it, and puts it in the middle.</summary>
        /// <param name="most">Further than this nothing may reach.</param>
        public void Frame(RectD area, RectD? most)
        {
            var (left, top, right, bottom) = (area.X, area.Y, area.Right, area.Bottom);
            foreach (var part in Parts.Where(p => !p.IsStandIn))
            {
                left = Math.Min(left, part.At.X + part.Area.X);
                top = Math.Min(top, part.At.Y + part.Area.Y);
                right = Math.Max(right, part.At.X + part.Area.Right);
                bottom = Math.Max(bottom, part.At.Y + part.Area.Bottom);
            }

            _isWide = true;
            if (most is not { } limit)
            {
                (_right, Bottom) = (right, bottom);
                return;
            }

            var all = new RectD(left, top, right - left, bottom - top);
            var kept = all.Intersect(limit);
            var by = new Vector2((float)(Math.Max(Edge, (width - kept.Width) / 2) - kept.X), (float)(Edge - kept.Y));
            Parts.ForEach(p => p.At += by);
            Clip = kept == all ? null : new(kept.X + by.X, kept.Y + by.Y, kept.Width, kept.Height);
            (_right, Bottom) = (kept.Right + by.X, kept.Bottom + by.Y);
        }

        public void Dispose() => _made.ForEach(p => p.Dispose());
    }
}
