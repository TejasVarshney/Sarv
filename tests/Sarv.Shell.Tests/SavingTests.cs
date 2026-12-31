using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Fakes;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public sealed class SavingTests : IDisposable
{
    private static readonly DateTimeOffset At = new(new DateTime(2026, 12, 31, 22, 15, 4, DateTimeKind.Local));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Sarv.Shell.Tests", Guid.NewGuid().ToString("N"));

    public SavingTests() => ResourceFile.Use();

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void A_drawing_becomes_a_file_to_open_again_and_a_picture_for_each_page()
    {
        var saved = new Saving(_folder).Write(Drawing(2), page => [.. page.Png, 9]);
        Assert.Equal(["2026-12-31 22.15.04-2.png", "2026-12-31 22.15.04.png", "2026-12-31 22.15.04.sarv"], Files());
        Assert.Equal((Path.Combine(_folder, "2026-12-31 22.15.04.png"), "Saved"), (saved.Path, saved.Message));
        Assert.Equal([1, 9], File.ReadAllBytes(saved.Path!));
        Assert.Equal([2, 9], File.ReadAllBytes(Path.Combine(_folder, "2026-12-31 22.15.04-2.png")));
        using var file = File.OpenRead(Path.Combine(_folder, "2026-12-31 22.15.04.sarv"));
        Assert.Equal(2, SavedDrawingFile.Read(file).Pages.Count);
    }

    [Fact]
    public void Twice_in_one_second_makes_two_files()
    {
        var saving = new Saving(_folder);
        saving.Write(Drawing(1), page => page.Png);
        var second = saving.Write(Drawing(1), page => page.Png);
        Assert.Equal(4, Files().Length);
        Assert.Equal("2026-12-31 22.15.04 (2).png", Path.GetFileName(second.Path));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_full_disk_says_so_and_leaves_no_half_file(int filesThatFit)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "mine.txt"), "stays");
        var made = 0;
        var saved = new Saving(_folder, path => made++ < filesThatFit ? File.Create(path) : new FullDisk(path)).Write(Drawing(2), page => page.Png);
        Assert.Null(saved.Path);
        Assert.Equal("The disk is full, so the drawing was not saved.", saved.Message);
        Assert.Equal(["mine.txt"], Files());
    }

    [Fact]
    public void Anything_else_that_goes_wrong_is_said_and_leaves_nothing()
    {
        var saved = new Saving(_folder).Write(Drawing(1), _ => throw new InvalidOperationException("no card"));
        Assert.Null(saved.Path);
        Assert.Equal("The drawing was not saved. Try again.", saved.Message);
        Assert.Empty(Files());
    }

    [Fact]
    public void A_folder_that_cannot_be_made_is_said()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "in the way");
        File.WriteAllText(file, "");
        Assert.Null(new Saving(file).Write(Drawing(1), page => page.Png).Path);
    }

    [Fact]
    public async Task What_is_in_sight_goes_on_a_fresh_picture_and_the_rest_on_its_own_with_each_monitors_scale()
    {
        var (left, right) = (FakeScreenReader.DefaultMonitor, new MonitorInfo("right", new(2000, 0, 1000, 800), 1.5, false));
        var empty = new MonitorInfo("empty", new(3000, 0, 1000, 800), 3, false);
        var old = FakeScreenReader.PictureOf(right) with { FullPng = Task.FromResult<byte[]>([7]) };
        var circle = new Circle(new(100, 100), 10, 10, null, null);
        var away = circle with { Center = new(2100, 50) };
        var log = new CallLog();
        var drawn = new List<(int Width, double Scale, Pt At, byte Png)>();
        var saved = await new Saving(_folder).SaveAsync(
            [new(Guid.NewGuid(), circle, circle, DrawnState.Visible, old), new(Guid.NewGuid(), away, away, DrawnState.ScrolledAway, old)],
            [left, right, empty], new FakeScreenReader(log), At, (page, scale) =>
            {
                drawn.Add((page.Width, scale, ((Circle)page.Commands.Single()).Center, page.Png[0]));
                return page.Png;
            });
        Assert.NotNull(saved.Path);
        Assert.Equal([(2000, 1, new(100, 100), 4), (1000, 1.5, new(100, 50), 7)], drawn);
        Assert.Equal(3, Files().Length);
    }

    [Fact]
    public async Task A_locked_screen_is_said()
    {
        var circle = new Circle(new(100, 100), 10, 10, null, null);
        var saved = await new Saving(_folder).SaveAsync(
            [new(Guid.NewGuid(), circle, circle, DrawnState.Visible, FakeScreenReader.PictureOf(FakeScreenReader.DefaultMonitor))],
            [FakeScreenReader.DefaultMonitor], new FakeScreenReader { IsUnavailable = true }, At, (page, _) => page.Png);
        Assert.Equal((null, "The drawing was not saved. Try again."), (saved.Path, saved.Message));
        Assert.Empty(Files());
    }

    private static SavedDrawing Drawing(int pages) => new(At, [.. Enumerable.Range(1, pages).Select(i =>
        new SavedPage([(byte)i], 100, 50, [new Circle(new(10, 10), 5, 5, null, null)]))]);

    private string[] Files() => Directory.Exists(_folder) ? [.. Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)] : [];

    /// <summary>The file comes into being, as on a real full disk, and then nothing fits.</summary>
    private sealed class FullDisk(string path) : FileStream(path, FileMode.Create)
    {
        private const int DiskFull = unchecked((int)0x80070070);

        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("There is not enough space on the disk.", DiskFull);

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("There is not enough space on the disk.", DiskFull);
    }
}
