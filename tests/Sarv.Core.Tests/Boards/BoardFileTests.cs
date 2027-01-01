using System.IO.Compression;
using Sarv.Core.Boards;
using Sarv.Core.Script;
using Sarv.Core.Tests.Scenes;

namespace Sarv.Core.Tests.Boards;

public class BoardFileTests
{
    private const string Answer = "9b2f7f0e-0000-0000-0000-000000000001";
    private const string Block = $$"""{"id":"b1","answer":"{{Answer}}","by":"teacher","content":{"note":"x"},"strokes":[]}""";

    [Fact]
    public void A_file_gives_back_everything()
    {
        var board = Sample();
        var opened = BoardFile.Read(Written(board));

        Assert.Equal((board.Id, board.Title, board.Made, board.Page), (opened.Id, opened.Title, opened.Made, opened.Page));
        Assert.Equal(board.Made.Offset, opened.Made.Offset);
        Assert.Equal(board.Blocks.Select(Describe), opened.Blocks.Select(Describe));
        Assert.Equal(board.Strokes.Select(Describe), opened.Strokes.Select(Describe));
        Assert.Equal(board.Talk, opened.Talk);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_says_whether_the_student_gave_the_title(bool isGiven)
    {
        var board = Sample() with { IsTitleGiven = isGiven };
        Assert.Equal(isGiven, BoardFile.Read(Written(board)).IsTitleGiven);
        Assert.Equal(board.Title, BoardFile.ReadHead(Written(board)).Title);
    }

    [Fact]
    public void An_older_file_does_not_say_who_gave_the_title() =>
        Assert.False(BoardFile.Read(Zip(Description("[1512,960]", Block, ""))).IsTitleGiven);

    [Fact]
    public void The_sample_has_every_kind_of_block() => Assert.Equal(7, Sample().Blocks.Select(b => b.Content.GetType()).Distinct().Count());

    [Fact]
    public void An_empty_board_can_be_kept() =>
        Assert.Empty(BoardFile.Read(Written(Sample() with { Title = "", Blocks = [], Strokes = [], Talk = [] })).Blocks);

    [Fact]
    public void One_block_that_cannot_be_read_does_not_lose_the_others()
    {
        var board = Sample();
        var empty = new BoardBlock("b99", Guid.Empty, Writer.Student, new BoardText(BoardTextKind.Note, ""));
        var opened = BoardFile.Read(Written(board with { Blocks = [empty, .. board.Blocks] }), out var skipped);
        Assert.Equal(board.Blocks.Select(b => b.Id), opened.Blocks.Select(b => b.Id));
        Assert.Contains("note", Assert.Single(skipped).Reason);
    }

    [Fact]
    public void A_block_that_is_nothing_for_a_board_is_said_too()
    {
        var other = Block.Replace("\"note\"", "\"say\"", StringComparison.Ordinal);
        Assert.Empty(BoardFile.Read(Zip(Description("[1512,960]", other, "")), out var skipped).Blocks);
        Assert.Equal("""{"say":"x"}""", Assert.Single(skipped).Text);
    }

    [Fact]
    public void Nothing_is_skipped_in_a_whole_file()
    {
        BoardFile.Read(Written(Sample()), out var skipped);
        Assert.Empty(skipped);
    }

    [Fact]
    public void A_damaged_file_says_so()
    {
        var whole = Written(Sample()).ToArray();
        Assert.Throws<InvalidDataException>(() => BoardFile.Read(new MemoryStream(whole[..(whole.Length / 2)])));
        Assert.Throws<InvalidDataException>(() => BoardFile.Read(new MemoryStream([1, 2, 3, 4])));
        Assert.Throws<NotSupportedException>(() => BoardFile.Read(Zip("""{"version":99}""")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"version":1}""")]
    public void A_damaged_description_is_refused(string description) =>
        Assert.Throws<InvalidDataException>(() => BoardFile.Read(Zip(description)));

    [Theory]
    [InlineData("[0,960]", "", "")]
    [InlineData("[1512]", "", "")]
    [InlineData("[1512,1e999]", "", "")]
    [InlineData("[1512,960]", $$"""{"id":"../b1","answer":"{{Answer}}","by":"teacher","content":{"note":"x"},"strokes":[]}""", "")]
    [InlineData("[1512,960]", Block + "," + Block, "")]
    [InlineData("[1512,960]", $$"""{"id":"b1","answer":"{{Answer}}","by":"nobody","content":{"note":"x"},"strokes":[]}""", "")]
    [InlineData("[1512,960]", $$"""{"id":"b1","answer":"{{Answer}}","by":"teacher","content":{"note":"x"},"strokes":[],"pin":[1]}""", "")]
    [InlineData("[1512,960]", $$"""{"id":"b1","answer":"{{Answer}}","by":"teacher","content":{"note":"x"},"picture":{"size":[1,1],"credit":"c"},"strokes":[]}""", "")]
    [InlineData("[1512,960]", "", """{"colour":"c","width":1,"points":[1,2,3]}""")]
    [InlineData("[1512,960]", "", """{"colour":"c","width":1,"points":[1,2],"pressures":[1,1]}""")]
    public void One_mistake_in_the_description_is_enough(string page, string blocks, string strokes) =>
        Assert.Throws<InvalidDataException>(() => BoardFile.Read(Zip(Description(page, blocks, strokes))));

    /// <summary>So that the ones above are refused for their one mistake.</summary>
    [Fact]
    public void The_same_description_without_a_mistake_is_read()
    {
        var board = BoardFile.Read(Zip(Description("[1512,960]", Block, """{"colour":"c","width":1,"points":[1,2]}""")));
        Assert.Equal("b1", Assert.Single(board.Blocks).Id);
        Assert.Equal(new(1, 2), Assert.Single(Assert.Single(board.Strokes).Points));
    }

    [Fact]
    public void For_a_list_only_the_beginning_is_read()
    {
        var board = Sample();
        var large = new PictureData(new byte[5_000_000], 900, 600, "", null);
        using var file = new Counting(Written(board with { Blocks = [.. board.Blocks.Select(b => b.Content is Picture ? b with { Picture = large } : b)] }).ToArray());
        Assert.Equal(new(board.Id, "कोशिका", board.Made), BoardFile.ReadHead(file));
        Assert.InRange(file.BytesRead, 1, 100_000);
    }

    [Fact]
    public void The_beginning_says_when_the_file_is_damaged()
    {
        var whole = Written(Sample()).ToArray();
        Assert.Throws<InvalidDataException>(() => BoardFile.ReadHead(new MemoryStream(whole[..(whole.Length / 2)])));
        Assert.Throws<NotSupportedException>(() => BoardFile.ReadHead(Zip("""{"version":99,"page":[1,1]}""")));
        Assert.All(["", "not json", "[]", """{"version":1}""", """{"version":1,"page":[1,1]}"""],
            d => Assert.Throws<InvalidDataException>(() => BoardFile.ReadHead(Zip(d))));
    }

    private static string Description(string page, string blocks, string strokes) =>
        $$"""{"version":1,"id":"{{Answer}}","title":"","made":"2027-01-02T03:04:05Z","page":{{page}},"blocks":[{{blocks}}],"strokes":[{{strokes}}],"talk":[]}""";

    private static BoardState Sample()
    {
        var blocks = SceneTests.Sample().Items.Select(i => i.Command).Where(Blackboard.IsBlock)
            .Append(new BoardText(BoardTextKind.Note, "यह केंद्रक है \"quoted\"\nline"))
            .Select((c, i) => new BoardBlock($"b{i + 1}", Guid.NewGuid(), i % 2 == 0 ? Writer.Teacher : Writer.Student, c)).ToList();
        PenStroke pen = new([new(1.25, -2), new(3, 4)], "#80FFFFFF", 2.5);
        blocks[1] = blocks[1] with { PinnedAt = new(-10.5, 20), Strokes = [pen, pen with { Points = [] }, pen with { Pressures = [0.25, 1] }] };
        var picture = blocks.FindIndex(b => b.Content is Picture);
        blocks[picture] = blocks[picture] with { Picture = new([1, 2, 3], 900, 600, "नाम, CC BY-SA 4.0", "https://example.org/a") };
        blocks.Add(new("b50", Guid.NewGuid(), Writer.Teacher, new Picture("root", "A root")) { Picture = new([4], 1, 2, "", null) });
        return new(
            Guid.NewGuid(), "कोशिका", new(2027, 1, 2, 3, 4, 5, TimeSpan.FromHours(5.5)), new(1512.5, 960), blocks,
            [pen], [new(true, "यह क्या है?"), new(false, "A cell.")]);
    }

    /// <summary>All fields as text, made without the code under test.</summary>
    private static string Describe(BoardBlock b) =>
        $"{b.Id} {b.Answer} {b.By} {SceneTests.Describe(b.Content)} {b.PinnedAt} {string.Join(';', b.Strokes.Select(Describe))} "
        + (b.Picture is { } p ? $"{Convert.ToHexString(p.Png)} {p.Width}x{p.Height} {p.Credit} {p.Source ?? "none"}" : "no picture");

    private static string Describe(PenStroke s) => $"{s.Colour} {s.Width} {string.Join(',', s.Points)} {(s.Pressures is { } p ? string.Join(',', p) : "none")}";

    private static MemoryStream Written(BoardState board)
    {
        var file = new MemoryStream();
        BoardFile.Write(file, board);
        file.Position = 0;
        return file;
    }

    private sealed class Counting(byte[] bytes) : MemoryStream(bytes)
    {
        public long BytesRead { get; private set; }

        public override int Read(Span<byte> buffer) => Count(base.Read(buffer));

        public override int Read(byte[] buffer, int offset, int count) => Count(base.Read(buffer, offset, count));

        private int Count(int read)
        {
            BytesRead += read;
            return read;
        }
    }

    private static MemoryStream Zip(string description)
    {
        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("board.json").Open()))
        {
            writer.Write(description);
        }

        file.Position = 0;
        return file;
    }
}
