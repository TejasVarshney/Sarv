using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;
using Sarv.Windows;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Sarv.Board.Tests;

public sealed class PageMakerTests
{
    private static readonly SizeD Page = new(1536, 960);

    /// <summary>The left edge of a page: its columns are in the middle.</summary>
    private static readonly double Left = BoardLayout.Margin + ((BoardLayout.ColumnsWidth(Page) - Page.Width) / 2);

    /// <summary>The real surface with the real graphics card, only without a window round it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Export_shows_what_the_board_shows(bool isLight)
    {
        var chalk = isLight ? Chalk.Light : Chalk.Dark;
        var board = Board(
            Heading("Cells"), Note("पौधे प्रकाश से भोजन बनाते हैं"), new BoardText(BoardTextKind.Fact, "Every living thing is made of cells"),
            new Formula(@"\frac{a}{b} = c^2", "a in metres"), new Table(["", "Plant", "Animal"], [["Wall", "yes", "no"]]), new Steps(["Look", "Draw"]),
            new Sketch(420, 260, [new Circle(new(110, 130), 42, 38, "Nucleus", null), new Box(new(20, 30, 300, 200), false, null, null)]));
        var wave = Enumerable.Range(0, 40).Select(i => new Pt(700 + (i * 6), 800 + (20 * Math.Sin(i / 3.0)))).ToList();
        board = board with
        {
            Blocks =
            [
                .. board.Blocks, new("b20", default, Writer.Student, Note("My own")) { PinnedAt = new(900, 700) },
                new("b21", default, Writer.Student, Note("With strokes")) { Strokes = [new([new(0, 0), new(90, 30)], Chalk.Dark.Student, 3)] },
            ],
            Strokes = [new(wave, "#FF8800", 5) { Pressures = [.. wave.Select((_, i) => i / 40.0)] }],
        };
        var page = PageMaker.Pages(board, chalk, 1).First();
        Assert.Equal((1536, 960), (page.Width, page.Height));
        Assert.True(OnTheScreen(board, chalk).AsSpan().SequenceEqual(page.Pixels), "The page differs from the board.");
    }

    [Fact]
    public void A_moved_block_below_the_last_page_is_still_exported()
    {
        var board = Board(Heading("Cells")) with { Strokes = [] };
        board = board with { Blocks = [.. board.Blocks, Moved("b9", new(200, 4000))] };
        var pages = PageMaker.Pages(board, Chalk.Dark, 1).ToList();
        Assert.Equal(2, pages.Count);
        Assert.All(pages, p => Assert.Equal((1536, 960), (p.Width, p.Height)));

        // On its own page it is as far down as it is there on the board.
        Assert.InRange(Written(pages[1]).Y, 160 - 4, 160 + 30);
    }

    [Fact]
    public void A_block_above_the_first_page_gets_a_page_before_it()
    {
        var pages = Split([(new(200, -500, 300, 40), "b1"), (new(64, 64, 300, 40), "b2")]);
        Assert.Equal([-960, 0], pages.Select(p => p.Area.Y));
        Assert.Equal(["b1", "b2"], pages.Select(p => p.Blocks.Single().Id));
    }

    [Fact]
    public void A_block_beside_the_page_makes_it_wider_and_nothing_else()
    {
        var page = Assert.Single(Split([(new(1800, 100, 300, 40), "b1"), (new(-800, 100, 300, 40), "b2"), (new(64, 64, 300, 40), "b3")]));
        Assert.Equal(new(-832, 0, 2132 + 832, 960), page.Area);
    }

    [Fact]
    public void A_block_over_the_edge_of_a_page_is_not_cut()
    {
        var pages = Split([(new(64, 900, 300, 100), "b1"), (new(64, 1200, 300, 40), "b2")]);
        Assert.Equal(["b1", "b2"], pages.Select(p => p.Blocks.Single().Id));
        Assert.Equal((1032, 960), (pages[0].Area.Height, pages[1].Area.Height));
    }

    [Fact]
    public void Pages_with_nothing_on_them_are_left_out() =>
        Assert.Equal([0, 9600], Split([(new(64, 64, 300, 40), "b1"), (new(64, 9700, 300, 40), "b2")]).Select(p => p.Area.Y));

    [Fact]
    public void Columns_are_in_the_middle_of_every_page() => Assert.All(
        Split([(new(64, 64, 300, 40), "b1"), (new(64, 1024, 300, 40), "b2")]), p => Assert.Equal((Left, 1536), (p.Area.X, p.Area.Width)));

    [Fact]
    public void A_stroke_on_empty_ground_is_exported_on_every_page_it_goes_over()
    {
        var board = Board() with { Strokes = [new([new(100, 900), new(1700, 1000)], Chalk.Dark.Student, 4)] };
        var pages = PageMaker.Split([], new Dictionary<string, RectD>(), board);
        Assert.Equal([0, 960], pages.Select(p => p.Area.Y));
        Assert.All(pages, p => Assert.Equal((960, 1704), (p.Area.Height, p.Area.Right)));
        Assert.Equal(2, PageMaker.Pages(board, Chalk.Dark, 1).Count(p => Written(p) != default));
    }

    [Fact]
    public void Strokes_that_reach_out_of_their_block_are_not_cut()
    {
        var block = Moved("b1", new(64, 64)) with { Strokes = [new([new(0, 0), new(-800, 10)], Chalk.Dark.Student, 4)] };
        var page = Assert.Single(PageMaker.Split([block], new Dictionary<string, RectD> { ["b1"] = new(64, 64, 300, 40) }, Board()));
        Assert.Equal(64 - 800 - 4 - 32, page.Area.X);
    }

    [Fact]
    public void A_picture_that_is_still_looked_for_is_its_caption()
    {
        var wanted = PageMaker.Pages(Board(new Picture("Plant cell", "A plant cell")), Chalk.Dark, 1).Single();
        Assert.Equal(PageMaker.Pages(Board(Note("A plant cell")), Chalk.Dark, 1).Single().Pixels, wanted.Pixels);
    }

    [Fact]
    public void A_picture_that_is_there_is_on_it()
    {
        var empty = PageMaker.Pages(Board(new Picture("x", "A plant cell")), Chalk.Dark, 1).Single();
        var board = Board(new Picture("x", "A plant cell"));
        board = board with { Blocks = [board.Blocks[0] with { Picture = new(empty.Png(), empty.Width, empty.Height, "Somebody, CC BY 4.0", null) }] };
        var page = PageMaker.Pages(board, Chalk.Dark, 1).Single();
        Assert.True(Count(page) > Count(empty) * 1.5, "Neither the picture nor who made it is there.");
    }

    [Fact]
    public void Twice_as_large_has_four_times_the_pixels_and_the_same_place()
    {
        var (small, large) = (PageMaker.Pages(Board(Heading("Cells")), Chalk.Dark, 1).Single(), PageMaker.Pages(Board(Heading("Cells")), Chalk.Dark, 2).Single());
        Assert.Equal((3072, 1920), (large.Width, large.Height));
        var (at, twice) = (Written(small), Written(large));
        Assert.InRange(twice.X, (at.X * 2) - 3, (at.X * 2) + 3);
        Assert.InRange(twice.Y, (at.Y * 2) - 3, (at.Y * 2) + 3);
    }

    /// <summary>A page that reached so far would be a strip with writing too small to read.</summary>
    [Fact]
    public void Something_very_far_away_gets_a_page_of_its_own()
    {
        var board = Board(Heading("Cells"));
        var pages = PageMaker.Pages(board with { Blocks = [.. board.Blocks, Moved("b9", new(30000, 100))] }, Chalk.Dark, 2).ToList();
        Assert.Equal([(3072, 1920), (3072, 1920)], pages.Select(p => (p.Width, p.Height)));
        Assert.All(pages, p => Assert.NotEqual(default, Written(p)));
    }

    [Fact]
    public void Pages_beside_each_other_come_from_the_left_to_the_right_before_the_next_row()
    {
        var pages = Split([(new(64, 1100, 300, 40), "b1"), (new(Left + (3 * 1536) + 100, 100, 300, 40), "b2"), (new(64, 64, 300, 40), "b3"), (new(Left - 1000, 100, 200, 40), "b4")]);
        Assert.Equal(["b4", "b3", "b2", "b1"], pages.Select(p => p.Blocks.Single().Id));
        Assert.Equal([Left - 1536, Left, Left + (3 * 1536), Left], pages.Select(p => p.Area.X));
    }

    [Fact]
    public void A_stroke_that_goes_far_to_the_side_is_on_every_page_it_goes_over()
    {
        var board = Board() with { Strokes = [new([new(100, 100), new(Left + (2 * 1536) + 100, 200)], Chalk.Dark.Student, 4)] };
        var pages = PageMaker.Split([], new Dictionary<string, RectD>(), board);
        Assert.Equal([Left, Left + 1536, Left + (2 * 1536)], pages.Select(p => p.Area.X));
        Assert.All(pages, p => Assert.Equal((1536, 960), (p.Area.Width, p.Area.Height)));
    }

    /// <summary>A slanting line goes past most pages of the rectangle round it. Those would be empty.</summary>
    [Fact]
    public void A_slanting_stroke_is_only_on_the_pages_it_crosses()
    {
        Pt At(double column, double row) => new(Left + (column * 1536), row * 960);
        var slanting = new PenStroke([At(0.5, 0.5), At(3.5, 3.5)], Chalk.Dark.Student, 4);
        var pages = PageMaker.Split([], new Dictionary<string, RectD>(), Board() with { Strokes = [slanting] });

        // Through three corners, where its width reaches into the pages on both sides.
        Assert.Equal(4 + 6, pages.Count);

        // Down, and then to the right: nothing in the upper right.
        var corner = new PenStroke([At(0.5, 0.5), At(0.5, 2.5), At(3.5, 2.5)], Chalk.Dark.Student, 4);
        pages = PageMaker.Split([], new Dictionary<string, RectD>(), Board() with { Strokes = [corner] });
        Assert.Equal([(0, 0), (0, 1), (0, 2), (1, 2), (2, 2), (3, 2)], pages.Select(p => ((int)((p.Area.X - Left) / 1536), (int)(p.Area.Y / 960))));

        var beside = new PenStroke([At(0.5, 0.2), At(3.5, 3.2)], Chalk.Dark.Student, 4);
        pages = PageMaker.Split([], new Dictionary<string, RectD>(), Board() with { Strokes = [beside] });
        Assert.Equal(7, pages.Count);
        Assert.All(PageMaker.Pages(Board() with { Strokes = [beside] }, Chalk.Dark, 1), p => Assert.NotEqual(default, Written(p)));
    }

    /// <summary>As when a stroke of a block goes very far. Each pixel takes four bytes, several times over.</summary>
    [Fact]
    public void No_page_has_more_than_16_million_pixels()
    {
        var board = Board(Heading("Cells"));
        board = board with { Blocks = [board.Blocks[0] with { Strokes = [new([new(0, 0), new(7000, 5000)], Chalk.Dark.Student, 4)] }] };
        var page = PageMaker.Pages(board, Chalk.Dark, 2).Single();
        Assert.InRange((long)page.Width * page.Height, 15_000_000, 16_000_000);
    }

    /// <summary>A page is 24 MB, and .NET is in no hurry to clear that away.</summary>
    [Fact]
    public void Pages_that_are_used_up_one_after_the_other_share_their_memory()
    {
        var board = Board(Heading("Cells"));
        board = board with { Blocks = [.. board.Blocks, Moved("b9", new(200, 4000)), Moved("b10", new(1800, 8000))] };
        var apart = PageMaker.Pages(board, Chalk.Dark, 1).ToList();
        byte[]? last = null;
        foreach (var (i, page) in PageMaker.Pages(board, Chalk.Dark, 1, usedUp: true).Index())
        {
            Assert.Equal(apart[i].Pixels, page.Pixels);
            Assert.Equal(i == 1, ReferenceEquals(last, page.Pixels));
            last = page.Pixels;
        }

        Assert.Equal(3, apart.Select(p => p.Pixels).Distinct().Count());
    }

    /// <summary>Each picture would otherwise wait with all its points until its page is drawn.</summary>
    [Fact]
    public void A_block_that_was_only_measured_is_let_go_of()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, null!, out var made).CheckError();
        using var device = made!;
        using var shapes = D2D1.D2D1CreateFactory<ID2D1Factory1>();
        using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
        using var d2dDevice = shapes.CreateDevice(dxgiDevice);
        using var plain = d2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        using var context = plain.QueryInterface<ID2D1DeviceContext1>();
        using var painter = new BoardPainter(shapes, context, () => true);
        var look = new BoardLook(new("", new(0, 0, 100, 100), 1, false), Chalk.Dark, Page);
        var block = Board(Heading("Cells")).Blocks[0];
        var size = painter.SizeOf(block, look);
        Assert.Equal(0, painter.Inks);
        Assert.Equal(painter.InkOf(block, look)!.Size, size);
        Assert.Equal(1, painter.Inks);
    }

    [Fact]
    public void A_block_that_cannot_be_drawn_costs_only_itself()
    {
        var board = Board(Note("One"), new Picture("x", "broken"));
        board = board with { Blocks = [board.Blocks[0], board.Blocks[1] with { Picture = new([1, 2, 3], 10, 10, "", null) }] };
        Assert.NotEqual(default, Written(PageMaker.Pages(board, Chalk.Dark, 1).Single()));
    }

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private static BoardText Heading(string text) => new(BoardTextKind.Heading, text);

    private static BoardBlock Moved(string id, Pt to) => new(id, default, Writer.Student, Note("Moved away")) { PinnedAt = to };

    private static BoardState Board(params ScriptCommand[] blocks) =>
        new(Guid.NewGuid(), "Cells", default, Page, [.. blocks.Select((b, i) => new BoardBlock($"b{i + 1}", default, Writer.Teacher, b))], [], []);

    private static IReadOnlyList<(RectD Area, IReadOnlyList<BoardBlock> Blocks)> Split((RectD Area, string Id)[] blocks) =>
        PageMaker.Split([.. blocks.Select(b => Moved(b.Id, new(b.Area.X, b.Area.Y)))], blocks.ToDictionary(b => b.Id, b => b.Area), Board());

    /// <summary>The first place from the top, and the first from the left, that is brighter than the dots of the dark board.</summary>
    private static Pt Written(PagePicture page)
    {
        var places = Bright(page).ToList();
        return places.Count == 0 ? default : new(places.Min(p => p % page.Width), places.Min(p => p / page.Width));
    }

    private static int Count(PagePicture page) => Bright(page).Count();

    private static IEnumerable<int> Bright(PagePicture page) =>
        Enumerable.Range(0, page.Width * page.Height).Where(i => page.Pixels[(i * 4) + 2] > 120);

    private static byte[] OnTheScreen(BoardState board, Chalk chalk)
    {
        var monitor = Monitors.All().First(m => m.IsPrimary) with { Bounds = new(0, 0, board.Page.Width, board.Page.Height), Scale = 1 };
        var look = new BoardLook(monitor, chalk, board.Page);
        var view = new BoardView(TimeProvider.System);
        view.StartAt(board.Page);
        var panel = new NoPanel();
        using var surface = new BoardSurface(panel);
        var sizes = board.Blocks.ToDictionary(b => b.Id, b => surface.Make(b, look)!.Size);
        var areas = BoardLayout.Place(board.Blocks, b => sizes[b.Id], board.Page);
        var frame = new BoardFrame(
            look, view.Camera, 1, 1, false, [.. board.Blocks.Select(b => new ShownBlock(b, new(areas[b.Id].X, areas[b.Id].Y), null, false, 1, false, null))], board.Strokes, null, null);

        // It draws into two pictures in turn, and only the one that is not shown can be read.
        surface.Render(frame);
        surface.Render(frame);
        return panel.Read();
    }

    private sealed class NoPanel : IPanel
    {
        private IDXGISwapChain1? _pictures;

        public double Scale => 1;

        public void Attach(IDXGISwapChain1 swapChain) => _pictures = swapChain;

        public void Detach() => _pictures = null;

        public void SetOpacity(double opacity)
        {
        }

        public byte[] Read()
        {
            using var device = _pictures!.GetDevice<ID3D11Device>();
            using var from = _pictures.GetBuffer<ID3D11Texture2D>(0);
            var about = from.Description;
            (about.Usage, about.BindFlags, about.CPUAccessFlags, about.MiscFlags) = (ResourceUsage.Staging, BindFlags.None, CpuAccessFlags.Read, ResourceOptionFlags.None);
            using var copy = device.CreateTexture2D(about);
            using var context = device.ImmediateContext;
            context.CopyResource(copy, from);
            var map = context.Map(copy, 0, MapMode.Read);
            var wide = (int)about.Width * 4;
            var pixels = new byte[wide * (int)about.Height];
            for (var y = 0; y < about.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(map.DataPointer + (nint)(y * map.RowPitch), pixels, y * wide, wide);
            }

            context.Unmap(copy, 0);
            return pixels;
        }
    }
}
