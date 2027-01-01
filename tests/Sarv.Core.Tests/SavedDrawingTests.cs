using System.IO.Compression;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;

namespace Sarv.Core.Tests.Scenes;

public class SavedDrawingTests
{
    private static readonly MonitorInfo Left = new("left", new RectD(-1920, 40, 1920, 1080), 1, false);
    private static readonly MonitorInfo Main = new("main", new RectD(0, 0, 2560, 1440), 1.5, true);
    private static readonly DateTimeOffset At = new(2027, 1, 2, 3, 4, 5, TimeSpan.FromHours(5.5));

    [Fact]
    public async Task Visible_drawings_go_on_the_fresh_picture_where_they_are_now()
    {
        var item = Item(CircleAt(-1000, 200), CircleAt(-1000, 500), DrawnState.Visible, Picture(Left, 1));

        var saved = await SavedDrawing.FromAsync([item], [Picture(Left, 9)], At);

        var page = Assert.Single(saved.Pages);
        Assert.Equal([9], page.Png);
        Assert.Equal((1920, 1080), (page.Width, page.Height));
        Assert.Equal(CircleAt(920, 160), Assert.Single(page.Commands));
        Assert.Equal(At, saved.SavedAt);
    }

    [Theory]
    [InlineData(DrawnState.WindowClosed)]
    [InlineData(DrawnState.WindowHidden)]
    [InlineData(DrawnState.ScrolledAway)]
    public async Task Drawings_out_of_sight_go_on_the_picture_they_were_made_on(DrawnState state)
    {
        var old = Picture(Main, 1);
        var saved = await SavedDrawing.FromAsync(
            [
                Item(CircleAt(9, 9), CircleAt(100, 100), state, old),
                Item(CircleAt(9, 9), CircleAt(300, 300), state, old),
                Item(CircleAt(500, 500), CircleAt(700, 700), DrawnState.Visible, Picture(Main, 2)),
            ],
            [Picture(Main, 9)], At);

        Assert.Equal(2, saved.Pages.Count);
        Assert.Equal([9], saved.Pages[0].Png);
        Assert.Equal([CircleAt(500, 500)], saved.Pages[0].Commands);
        Assert.Equal([1], saved.Pages[1].Png);
        Assert.Equal([CircleAt(100, 100), CircleAt(300, 300)], saved.Pages[1].Commands);
    }

    [Fact]
    public async Task Faint_ones_count_as_in_sight()
    {
        var saved = await SavedDrawing.FromAsync([Item(CircleAt(5, 5), CircleAt(1, 1), DrawnState.Faint, Picture(Main, 1))], [Picture(Main, 9)], At);
        Assert.Equal([9], Assert.Single(saved.Pages).Png);
    }

    [Fact]
    public async Task Two_monitors_give_two_pages_and_one_without_drawings_gives_none()
    {
        var third = Picture(new MonitorInfo("third", new RectD(2560, 0, 100, 100), 1, false), 7);
        var saved = await SavedDrawing.FromAsync(
            [
                Item(CircleAt(-100, 100), CircleAt(-100, 100), DrawnState.Visible, Picture(Left, 1)),
                Item(CircleAt(100, 100), CircleAt(100, 100), DrawnState.Visible, Picture(Main, 2)),
            ],
            [Picture(Main, 8), third, Picture(Left, 9)], At);
        Assert.Equal([8, 9], saved.Pages.Select(p => p.Png[0]));
    }

    [Fact]
    public async Task A_drawing_in_sight_without_a_fresh_picture_is_not_lost()
    {
        var saved = await SavedDrawing.FromAsync([Item(CircleAt(5, 5), CircleAt(1, 1), DrawnState.Visible, Picture(Main, 1))], [], At);
        Assert.Equal([CircleAt(1, 1)], Assert.Single(saved.Pages).Commands);
    }

    [Fact]
    public void A_saved_file_opens_with_the_same_pages()
    {
        var saved = new SavedDrawing(At,
        [
            new([1, 2, 3], 1920, 1080, [new Circle(new(10.5, 20), 30, 40, "केंद्रक", null), new WrittenText("F = ma", new(1, 2))]),
            new([4], 100, 50, []),
        ]);
        using var file = new MemoryStream();
        SavedDrawingFile.Write(file, saved);
        file.Position = 0;

        var opened = SavedDrawingFile.Read(file);

        Assert.Equal(saved.SavedAt, opened.SavedAt);
        Assert.Equal(2, opened.Pages.Count);
        Assert.All(saved.Pages.Zip(opened.Pages), p =>
        {
            Assert.Equal(p.First.Png, p.Second.Png);
            Assert.Equal((p.First.Width, p.First.Height), (p.Second.Width, p.Second.Height));
            Assert.Equal(p.First.Commands, p.Second.Commands);
        });
    }

    [Fact]
    public void A_file_of_another_version_is_refused() =>
        Assert.Throws<NotSupportedException>(() => SavedDrawingFile.Read(Zip("""{"version":2}""")));

    [Fact]
    public void A_file_that_is_no_zip_is_damaged() =>
        Assert.Throws<InvalidDataException>(() => SavedDrawingFile.Read(new MemoryStream([1, 2, 3, 4])));

    [Theory]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"saved":"2027-01-02T03:04:05Z","pages":[{"picture":"page-1.png","size":[1],"commands":[]}]}""")]
    [InlineData("""{"version":1,"saved":"2027-01-02T03:04:05Z","pages":[{"picture":"missing.png","size":[1,1],"commands":[]}]}""")]
    [InlineData("""{"version":1,"saved":"2027-01-02T03:04:05Z","pages":[{"picture":"../page-1.png","size":[1,1],"commands":[]}]}""")]
    [InlineData("not json")]
    public void A_damaged_description_is_refused(string description) =>
        Assert.Throws<InvalidDataException>(() => SavedDrawingFile.Read(Zip(description)));

    [Fact]
    public void The_day_is_known_without_the_pictures()
    {
        // The pictures that the description names are not there, and nobody misses them.
        Assert.Equal(At, SavedDrawingFile.ReadSavedAt(Zip($$"""{"version":1,"saved":"{{At:O}}","pages":[{"picture":"page-7.png","size":[1,1],"commands":[]}]}""")));
        Assert.Throws<InvalidDataException>(() => SavedDrawingFile.ReadSavedAt(Zip("""{"version":1,"pages":[]}""")));
        Assert.Throws<NotSupportedException>(() => SavedDrawingFile.ReadSavedAt(Zip("""{"version":2,"pages":[]}""")));
    }

    private static MemoryStream Zip(string description)
    {
        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("drawing.json").Open()))
            {
                writer.Write(description);
            }

            foreach (var name in new[] { "page-1.png", "../page-1.png" })
            {
                using var picture = zip.CreateEntry(name).Open();
                picture.WriteByte(1);
            }
        }

        file.Position = 0;
        return file;
    }

    private static Circle CircleAt(double x, double y) => new(new(x, y), 10, 10, null, null);

    private static DrawnItem Item(ScriptCommand now, ScriptCommand asMade, DrawnState state, ScreenPicture picture) =>
        new(Guid.NewGuid(), now, asMade, state, picture);

    private static ScreenPicture Picture(MonitorInfo monitor, byte mark) =>
        new(new([0], 1, 1), PixelMap.For(monitor), monitor, new GrayFrame([], 0, 0), [], Task.FromResult<byte[]>([mark]));
}
