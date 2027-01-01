using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Tests.Boards;

/// <summary>Sizes are given, not measured. This page has two columns, at 64 and 672, from 64 down to 896.</summary>
public class BoardLayoutTests
{
    private static readonly SizeD Page = new(1512, 960);

    [Theory]
    [InlineData(300, 1)]
    [InlineData(1295, 1)]
    [InlineData(1296, 2)]
    [InlineData(1512, 2)]
    [InlineData(1920, 3)]
    public void As_many_columns_as_fit_and_at_least_one(double width, int columns) =>
        Assert.Equal(columns, BoardLayout.Columns(new(width, 960)));

    [Theory]
    [InlineData(300, 560)]
    [InlineData(1536, 1168)]
    [InlineData(1920, 1776)]
    public void Knows_how_wide_the_columns_are_together(double width, double together) =>
        Assert.Equal(together, BoardLayout.ColumnsWidth(new(width, 960)));

    [Fact]
    public void Flows_down_then_right_then_to_the_next_page() => Assert.Equal(
        [new(64, 64), new(64, 488), new(672, 64), new(672, 488), new(64, 1024)],
        Places(Note(400), Note(400), Note(400), Note(400), Note(400)));

    [Fact]
    public void A_pinned_block_stays_and_others_go_around() => Assert.Equal(
        [new(64, 64), new(64, 324), new(64, 200)],
        Places(Note(120), Note(120), Pinned(64, 200, 100)));

    [Fact]
    public void A_heading_does_not_stay_alone_at_the_bottom()
    {
        // With the space below it, the first one uses 760. That leaves 72.
        Assert.Equal([new(64, 64), new(672, 64)], Places(Note(736), Heading(60)));
        Assert.Equal([new(64, 64), new(64, 824)], Places(Note(736), Note(60)));
    }

    [Fact]
    public void A_heading_stays_when_there_is_room_below_it()
    {
        // It ends at 656, and the column at 896. So there is room for 240.
        Assert.Equal(new(64, 596), Places(Note(508), Heading(60))[1]);
        Assert.Equal(new(672, 64), Places(Note(509), Heading(60))[1]);
        Assert.Equal(new(672, 64), Places(Note(508), Heading(61))[1]);
    }

    [Fact]
    public void A_block_higher_than_a_page_gets_a_column_of_its_own() => Assert.Equal(
        [new(64, 64), new(672, 64), new(64, 1024)],
        Places(Note(100), Note(900), Note(100)));

    /// <summary>The high one reaches down to 1564, into the first column of the next page.</summary>
    [Fact]
    public void Blocks_of_the_next_page_go_around_one_that_reaches_into_it() => Assert.Equal(
        [new(64, 64), new(672, 64), new(64, 1588), new(672, 1024)],
        Places(Note(1500), Note(800), Note(200), Note(800)));

    [Fact]
    public void No_two_flowing_blocks_ever_overlap()
    {
        var random = new Random(20270101);
        for (var board = 0; board < 200; board++)
        {
            var page = new SizeD(random.Next(700, 2600), random.Next(500, 1500));
            var blocks = Enumerable.Range(0, random.Next(1, 40)).Select(_ => random.Next(10) switch
            {
                0 or 1 => Pinned(random.Next(-200, 2600), random.Next(-200, 4000), random.Next(20, 600)),
                2 => Heading(random.Next(40, 90)),
                3 => Note(random.Next(500, 3000)),
                _ => Note(random.Next(20, 500)),
            }).ToList();
            var areas = Areas(blocks, page);
            for (var i = 0; i < blocks.Count; i++)
            {
                if (blocks[i].Block.PinnedAt is { } pin)
                {
                    Assert.Equal(pin, new Pt(areas[i].X, areas[i].Y));
                    continue;
                }

                Assert.All(areas.Where((_, other) => other != i), a => Assert.Equal(0, a.Intersect(areas[i]).Width));
                Assert.InRange((areas[i].X - 64) / 608, 0, BoardLayout.Columns(page) - 1);
                var bottomOfPage = ((Math.Floor(areas[i].Y / page.Height) + 1) * page.Height) - 64;
                Assert.True(areas[i].Bottom <= bottomOfPage || areas[i].Height > page.Height - 128);
            }
        }
    }

    [Fact]
    public void Nothing_gives_nothing() => Assert.Empty(BoardLayout.Place([], _ => default, Page));

    private static List<Pt> Places(params (BoardBlock Block, double Height)[] blocks) =>
        [.. Areas(blocks, Page).Select(a => new Pt(a.X, a.Y))];

    /// <summary>In the order of the blocks.</summary>
    private static List<RectD> Areas(IReadOnlyList<(BoardBlock Block, double Height)> blocks, SizeD page)
    {
        var named = blocks.Select((b, i) => (Block: b.Block with { Id = $"b{i + 1}" }, b.Height)).ToList();
        var heights = named.ToDictionary(b => b.Block.Id, b => b.Height);
        var places = BoardLayout.Place([.. named.Select(b => b.Block)], b => new(560, heights[b.Id]), page);
        Assert.Equal(blocks.Count, places.Count);
        Assert.All(places, p => Assert.Equal((560, heights[p.Key]), (p.Value.Width, p.Value.Height)));
        return [.. named.Select(b => places[b.Block.Id])];
    }

    private static (BoardBlock Block, double Height) Note(double height) => Block(BoardTextKind.Note, height);

    private static (BoardBlock Block, double Height) Heading(double height) => Block(BoardTextKind.Heading, height);

    private static (BoardBlock Block, double Height) Pinned(double x, double y, double height) =>
        Note(height) is var note ? (note.Block with { PinnedAt = new(x, y) }, height) : default;

    private static (BoardBlock Block, double Height) Block(BoardTextKind kind, double height) =>
        (new("", Guid.Empty, Writer.Teacher, new BoardText(kind, "x")), height);
}
