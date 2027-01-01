using System.Numerics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Ink.Tests;

/// <summary>What is on the blackboard, as ink.</summary>
public sealed class BlockTests : IDisposable
{
    private const double Column = BoardLayout.Column;
    private const double MostHeight = 832;
    private static readonly Pt Corner = new(20, 20);
    private static readonly TimeSpan Later = TimeSpan.FromHours(1);

    private static readonly Sketch Cell = new(400, 300,
    [
        new Circle(new(200, 150), 180, 130, "Cell", null),
        new Circle(new(180, 150), 45, 40, "केंद्रक", null),
        new PointedLabel("Membrane", new(300, 20), new(340, 70)),
        new Polyline(PolylineKind.Arrow, [new(20, 280), new(90, 210)], false, "O₂"),
        new WrittenText("× 400", new(320, 270)),
    ]);

    private readonly Paper _paper = new(620, 1000);
    private readonly BlockMaker _maker;

    public BlockTests() => _maker = new(_paper.Context, Chalk.Dark);

    public static TheoryData<BoardBlock> Blocks => new(Contents().Select((c, i) => Of(c) with { Id = $"b{i + 1}" })
        .Append(Of(new Picture("Leaf", "A leaf")) with { Picture = Leaf(900, 600) }));

    [Theory]
    [MemberData(nameof(Blocks))]
    public void Has_a_size_within_its_column(BoardBlock block)
    {
        using var ink = _maker.Make(block, Column, MostHeight);
        Assert.InRange(ink.Size.Width, 1, Column);
        Assert.InRange(ink.Size.Height, 1, MostHeight);
        Assert.True(ink.Duration > TimeSpan.Zero);
    }

    /// <summary>The board keeps finished blocks as pictures of this size, and puts the next one right beside.</summary>
    [Theory]
    [MemberData(nameof(Blocks))]
    public void All_ink_lies_within_its_size(BoardBlock block)
    {
        using var ink = _maker.Make(block, Column, MostHeight);
        var painted = _paper.Ink(Paint(ink, Later)).ToList();
        Assert.True(painted.Count > 50);
        Assert.InRange(painted.Min(p => p.X), Corner.X, 600);
        Assert.InRange(painted.Min(p => p.Y), Corner.Y, 900);
        Assert.InRange(painted.Max(p => p.X), 0, Math.Ceiling(Corner.X + ink.Size.Width));
        Assert.InRange(painted.Max(p => p.Y), 0, Math.Ceiling(Corner.Y + ink.Size.Height));
    }

    [Fact]
    public void Long_text_wraps_and_grows_downwards()
    {
        using var one = Make(new BoardText(BoardTextKind.Note, "Cell"));
        foreach (var text in new[] { string.Join(' ', Enumerable.Repeat("cell", 60)), new string('n', 300) })
        {
            using var many = Make(new BoardText(BoardTextKind.Note, text));
            Assert.InRange(many.Size.Width, 300, Column);
            Assert.True(many.Size.Height > one.Size.Height * 3);
        }
    }

    /// <summary>A text box over a block must have its letters where the block has them, or they would jump when it opens.</summary>
    [Fact]
    public void Says_where_the_text_of_a_block_begins()
    {
        ScriptCommand[] contents =
        [
            new BoardText(BoardTextKind.Heading, "HHH"), new BoardText(BoardTextKind.Note, "HHH"), new BoardText(BoardTextKind.Fact, "HHH"),
            new Definition("HHH", "HHH"), new Steps(["HHH"]),
        ];
        foreach (var content in contents)
        {
            var place = BlockMaker.TextOf(content)!.Value;
            using var ink = Make(content);
            Assert.Contains(place.Size, ink.TextSizes);
            var (left, top) = (Corner.X + place.Left, Corner.Y + place.Top);
            var beside = _paper.Ink(Paint(ink, Later)).Where(p => p.X > left - 6 && p.Y > top + (place.Size * 0.5) && p.Y < top + (place.Size * 0.9)).ToList();
            Assert.InRange(beside.Min(p => p.X), left, left + 5);
        }

        Assert.Null(BlockMaker.TextOf(Cell));
        Assert.Null(BlockMaker.TextOf(new Formula("a", "b")));
    }

    [Fact]
    public void A_table_of_40_rows_is_shrunk_to_a_page()
    {
        using var ink = Make(new Table(["Element", "Symbol", "Number"], [.. Enumerable.Range(1, 40).Select(i => new[] { $"Element {i}", "He", $"{i}" })]));
        Assert.InRange(ink.Size.Height, MostHeight / 2, MostHeight);
        Assert.InRange(ink.Size.Width, 100, Column);
    }

    [Fact]
    public void A_table_with_long_cells_wraps_them()
    {
        using var ink = Make(new Table(["Kind", "What it does"], [["Osmosis", string.Join(' ', Enumerable.Repeat("water moves", 12))]]));
        Assert.InRange(ink.Size.Width, Column * 0.8, Column);
        Assert.InRange(ink.Size.Height, 120, 400);
    }

    /// <summary>Also in another run of the program, where hash codes are others.</summary>
    [Fact]
    public void The_same_block_gives_the_same_picture()
    {
        foreach (var block in new[] { Of(Cell), Of(new Steps(["one", "two"])), Of(new Formula(@"\frac{a}{b}", "why")) })
        {
            using var first = _maker.Make(block, Column, MostHeight);
            using var again = _maker.Make(block with { Answer = Guid.NewGuid() }, Column, MostHeight);
            Assert.Equal(Paint(first, Later), Paint(again, Later));
            Assert.Equal(Paint(first, first.Duration / 2), Paint(again, again.Duration / 2));
        }
    }

    [Theory]
    [MemberData(nameof(Blocks))]
    public void Nothing_is_drawn_at_the_start_and_all_at_the_end(BoardBlock block)
    {
        using var ink = _maker.Make(block, Column, MostHeight);
        Assert.Empty(_paper.Ink(Paint(ink, TimeSpan.Zero)));
        Assert.Empty(_paper.Ink(Paint(ink, -Later)));
        var whole = Paint(ink, Later);
        var half = _paper.Ink(Paint(ink, ink.Duration / 2)).Count();
        Assert.InRange(half, 1, _paper.Ink(whole).Count() - 1);
        Assert.Equal(whole, Paint(ink, ink.Duration));
    }

    [Fact]
    public void Nobody_waits_long_for_a_long_block()
    {
        using var table = Make(new Table(["a", "b", "c"], [.. Enumerable.Range(1, 40).Select(i => new[] { $"Element {i}", "He", $"{i}" })]));
        using var note = Make(new BoardText(BoardTextKind.Note, "Plants make sugar"));
        Assert.InRange(table.Duration.TotalSeconds, 3, 6.001);
        Assert.InRange(note.Duration.TotalSeconds, 0.5, 2.5);
    }

    [Fact]
    public void Faint_ink_is_fainter()
    {
        using var ink = Make(new BoardText(BoardTextKind.Fact, "Water boils at 100 °C"));
        int Most(float opacity) => _paper.Paint(() => ink.Draw(_paper.Context, Corner, Later, opacity)).Where((_, i) => i % 4 == 3).Max();
        Assert.Equal(0, Most(0));
        Assert.InRange(Most(0.25f), 40, 66);
        Assert.Equal(255, Most(1));
    }

    /// <summary>The board zooms and scrolls through the transform, and an export draws larger with it.</summary>
    [Fact]
    public void It_follows_the_transform_and_leaves_it_as_it_was()
    {
        using var ink = Make(new BoardText(BoardTextKind.Fact, "Water"));
        var plain = _paper.Ink(Paint(ink, Later)).ToList();
        var moved = Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(-10, 30);
        var large = _paper.Ink(_paper.Paint(() =>
        {
            _paper.Context.Transform = moved;
            ink.Draw(_paper.Context, Corner, Later, 1);
            Assert.Equal(moved, _paper.Context.Transform);
        })).ToList();
        Assert.InRange(large.Min(p => p.X), (plain.Min(p => p.X) * 2) - 12, (plain.Min(p => p.X) * 2) - 7);
        Assert.InRange(large.Max(p => p.Y), (plain.Max(p => p.Y) * 2) + 27, (plain.Max(p => p.Y) * 2) + 33);
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(900, 600)]
    [InlineData(600, 600)]
    [InlineData(300, 900)]
    [InlineData(40, 30)]
    public void A_picture_that_arrives_later_moves_nothing(int width, int height)
    {
        var block = Of(new Picture("Leaf", "The parts of a leaf"));
        using var before = _maker.Make(block, Column, MostHeight);
        using var after = _maker.Make(block with { Picture = Leaf(width, height) }, Column, MostHeight);
        Assert.Equal(before.Size, after.Size);
    }

    [Fact]
    public void A_wide_picture_leaves_no_hole()
    {
        var block = Of(new Picture("Coast", "The coast"));
        using var before = _maker.Make(block, Column, MostHeight);
        using var after = _maker.Make(block with { Picture = Leaf(1600, 400) }, Column, MostHeight);
        Assert.InRange(after.Size.Height, 140, before.Size.Height - 200);
    }

    /// <summary>By then the student has seen the frame and the caption, perhaps half written.</summary>
    [Theory]
    [InlineData(900, 600)]
    [InlineData(1600, 400)]
    public void A_found_picture_fades_in_from_what_is_there(int width, int height)
    {
        var block = Of(new Picture("Leaf", "The parts of a leaf"));
        using var before = _maker.Make(block, Column, MostHeight);
        using var after = _maker.Make(block with { Picture = Leaf(width, height) }, Column, MostHeight);
        Assert.Equal(before.Duration, after.Duration);
        Assert.Equal(Paint(before, Later), Paint(after, Later, 0));
        Assert.Equal(Paint(before, before.Duration / 2), Paint(after, before.Duration / 2, 0));

        int[] middles = [.. new[] { 0, 0.5, 1 }.Select(f => Strength(Paint(after, Later, f), 300, 60))];
        Assert.Equal(0, middles[0]);
        Assert.InRange(middles[1], 120, 135);
        Assert.Equal(255, middles[2]);

        int Strength(byte[] pixels, int x, int y) => pixels[(((y * _paper.Width) + x) * 4) + 3];
    }

    [Fact]
    public void A_picture_that_cannot_be_read_is_refused_when_it_is_made()
    {
        var block = Of(new Picture("Leaf", "A leaf")) with { Picture = new([1, 2, 3], 900, 600, "Name", null) };
        Assert.ThrowsAny<Exception>(() => _maker.Make(block, Column, MostHeight));
        Assert.Equal(0, _maker.Kept);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(1600)]
    [InlineData(6000)]
    public void Words_in_a_sketch_stay_readable(double width)
    {
        double Large(double share) => width * share;
        using var ink = Make(new Sketch(width, width * 0.6,
        [
            new Circle(new(Large(0.5), Large(0.3)), Large(0.2), Large(0.2), "Nucleus", null),
            new WrittenText("Cell", new(Large(0.05), Large(0.05))),
            new PointedLabel("Wall", new(Large(0.8), Large(0.1)), new(Large(0.7), Large(0.3))),
        ]));
        Assert.Equal(3, ink.TextSizes.Count());
        Assert.All(ink.TextSizes, size => Assert.InRange(size, 15, 24));
    }

    [Theory]
    [InlineData(4000, 1000)]
    [InlineData(1000, 4000)]
    public void Words_stay_readable_when_shapes_reach_over_the_edge(double width, double height)
    {
        using var ink = Make(new Sketch(width, height,
        [
            new Circle(new(width / 2, height / 2), width * 0.7, height * 0.7, "All", null),
            new Box(new(0, 0, width, height), false, "Edge", null),
            new WrittenText("Below", new(0, height)),
        ]));
        Assert.All(ink.TextSizes, size => Assert.InRange(size, 15, 24));
        var painted = _paper.Ink(Paint(ink, Later)).ToList();
        Assert.True(painted.Max(p => p.X) <= Corner.X + ink.Size.Width && painted.Max(p => p.Y) <= Corner.Y + ink.Size.Height);
        Assert.True(painted.Min(p => p.X) >= Corner.X && painted.Min(p => p.Y) >= Corner.Y);
    }

    [Fact]
    public void A_table_as_wide_as_its_column_is_not_shrunk()
    {
        using var ink = Make(new Table(["Kind", "What it does"], [["Osmosis", string.Join(' ', Enumerable.Repeat("water moves", 12))]]));
        Assert.Equal(Column, ink.Size.Width);
        Assert.All(ink.TextSizes, size => Assert.Equal(21, size));
    }

    [Fact]
    public void A_student_writes_in_another_colour()
    {
        using var ink = _maker.Make(Of(new BoardText(BoardTextKind.Note, "Mine")) with { By = Writer.Student }, Column, MostHeight);
        var pixels = Paint(ink, Later);
        var full = Enumerable.Range(0, pixels.Length / 4).First(i => pixels[(i * 4) + 3] == 255) * 4;
        Assert.Equal((0xC7, 0xB3, 0xFF), (pixels[full], pixels[full + 1], pixels[full + 2]));
    }

    /// <summary>One bad block must cost only itself: an exception that can be caught, and that comes before anything is drawn.</summary>
    [Fact]
    public void A_strange_block_fails_when_made_or_is_drawn()
    {
        ScriptCommand[] strange =
        [
            new Say("nothing for a board"),
            new BoardText(BoardTextKind.Heading, ""),
            new BoardText(BoardTextKind.Note, " "),
            new BoardText(BoardTextKind.Fact, "\0\u0007 \uD83D 😀\r\n\n"),
            new BoardText(BoardTextKind.Note, new string('न', 4000)),
            new Definition("", ""),
            new Formula("", ""),
            new Formula("", "only a note"),
            new Table([], []),
            new Table([], [[]]),
            new Table(["a"], [["1", "2", "3"], []]),
            new Table([.. Enumerable.Repeat("wide words here", 30)], [[.. Enumerable.Repeat("incomprehensibilities", 30)]]),
            new Steps([]),
            new Steps(["", "two"]),
            new Sketch(100, 100, []),
            new Sketch(0, 0, [new Circle(new(5, 5), 5, 5, "a", null)]),
            new Sketch(-5, 10, [new Circle(new(5, 5), 5, 5, "a", null)]),
            new Sketch(0.001, 1e12, [new Circle(new(5, 5), 5, 5, "a", null)]),
            new Sketch(double.NaN, 100, [new Circle(new(5, 5), 5, 5, "a", null)]),
            new Sketch(100, 100, [new Circle(new(double.NaN, 5), double.PositiveInfinity, 5, "a", null)]),
            new Sketch(100, 100, [new Circle(new(50, 50), 180, 190, "larger than the sketch", null), new Say("no"), new Polyline(PolylineKind.Path, [], false, "none")]),
            new Sketch(100, 100, [new Box(new(20, 20, -5, 0), false, "b", null), new Polyline(PolylineKind.Arrow, [new(5, 5)], false, "one point")]),
            new Picture("", ""),
        ];
        foreach (var content in strange)
        {
            BlockInk ink;
            try
            {
                ink = Make(content);
            }
            catch (Exception)
            {
                continue;
            }

            using (ink)
            {
                Assert.InRange(ink.Size.Width, 1, Column);
                Assert.InRange(ink.Size.Height, 1, MostHeight);
                Paint(ink, ink.Duration / 2);
                Paint(ink, Later);
            }
        }

        Assert.Equal(0, _maker.Kept);
    }

    [Fact]
    public void Nothing_is_kept_of_a_block_that_is_gone()
    {
        foreach (var content in Contents())
        {
            Make(content).Dispose();
        }

        Assert.Equal(0, _maker.Kept);
    }

    [Fact]
    public void Every_chalk_can_be_read_on_its_board()
    {
        foreach (var chalk in new[] { Chalk.Dark, Chalk.Light })
        {
            var board = Light(chalk.Board);
            Assert.All(new[] { chalk.Text, chalk.Heading, chalk.Fact, chalk.Term, chalk.Formula, chalk.Student }, colour =>
                Assert.InRange((Math.Max(board, Light(colour)) + 0.05) / (Math.Min(board, Light(colour)) + 0.05), 4.5, 21));
            Assert.InRange((Math.Max(board, Light(chalk.Dot)) + 0.05) / (Math.Min(board, Light(chalk.Dot)) + 0.05), 1.1, 2);
        }

        // As the rules for readable web pages count it.
        static double Light(string colour)
        {
            var pen = new InkStyle(colour, 1).Pen;
            static double Part(float c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            return (0.2126 * Part(pen.R)) + (0.7152 * Part(pen.G)) + (0.0722 * Part(pen.B));
        }
    }

    public void Dispose()
    {
        _maker.Dispose();
        _paper.Dispose();
    }

    private static IEnumerable<ScriptCommand> Contents() =>
    [
        new BoardText(BoardTextKind.Heading, "Photosynthesis"),
        new BoardText(BoardTextKind.Heading, "प्रकाश संश्लेषण: पौधे अपना भोजन कैसे बनाते हैं"),
        new BoardText(BoardTextKind.Note, "Plants make sugar from light"),
        new BoardText(BoardTextKind.Note, "पौधे सूर्य के प्रकाश से अपना भोजन बनाते हैं और ऑक्सीजन छोड़ते हैं"),
        new BoardText(BoardTextKind.Fact, "Water boils at 100 °C at sea level, and at a lower temperature on a mountain"),
        new BoardText(BoardTextKind.Fact, "जल 100 °C पर उबलता है"),
        new Definition("Osmosis", "Water moves through a membrane to where more is dissolved"),
        new Definition("परासरण", "जल का झिल्ली के पार जाना"),
        new Formula(@"\frac{-b \pm \sqrt{b^2-4ac}}{2a}", "for a x² + b x + c = 0"),
        new Formula(@"\text{बल} = m \times a", "न्यूटन का दूसरा नियम"),
        new Table(["Part", "Job"], [["Nucleus", "Holds the DNA"], ["Mitochondria", "Release energy"]]),
        new Table(["भाग", "काम"], [["केंद्रक", "डी.एन.ए. रखता है"], ["Cell wall", ""]]),
        new Steps(["Take in light", "Split water", "Make sugar from carbon dioxide and what the light reactions gave"]),
        new Steps(["प्रकाश लेना", "जल को तोड़ना"]),
        Cell,
        new Picture("Leaf", "पत्ती के भाग: the parts of a leaf"),
    ];

    private static BoardBlock Of(ScriptCommand content) => new("b7", Guid.NewGuid(), Writer.Teacher, content);

    private static PictureData Leaf(int width, int height) => new(Paper.Png(width, height), width, height, "Jon Sullivan, public domain", null);

    private BlockInk Make(ScriptCommand content) => _maker.Make(Of(content), Column, MostHeight);

    private byte[] Paint(BlockInk ink, TimeSpan sinceStart, double found = 1) =>
        _paper.Paint(() => ink.Draw(_paper.Context, Corner, sinceStart, 1, found));
}
