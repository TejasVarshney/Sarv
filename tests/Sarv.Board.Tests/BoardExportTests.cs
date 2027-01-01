using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Fakes;
using Sarv.Ink;
using Windows.Graphics.Imaging;

namespace Sarv.Board.Tests;

/// <summary>From the button on the board to the files.</summary>
public sealed class BoardExportTests : IDisposable
{
    private static readonly MonitorInfo Screen = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1200), 1.25, true);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Sarv.Board.Tests", Guid.NewGuid().ToString("N"));
    private readonly FakeSettings _settings = new();
    private readonly OneThread _ui = new();
    private readonly StandInWindow _window = new() { HasMotion = false };
    private readonly List<Exported> _told = [];
    private readonly List<(BoardState Board, Chalk Chalk)> _drawn = [];
    private readonly BoardStage _stage;
    private int _pages = 1;

    /// <summary>What goes wrong after the pages.</summary>
    private Exception? _fault;

    /// <summary>What holds the drawing of the pages up.</summary>
    private ManualResetEventSlim _may = new(true);

    public BoardExportTests()
    {
        _stage = new(_ui.Queue, _settings, TimeProvider.System, _ => _window) { Words = SomeWords.All, Exports = Exports() };
        _stage.Exported += e =>
        {
            lock (_told)
            {
                _told.Add(e);
            }
        };
    }

    public void Dispose()
    {
        _may.Set();
        _stage.Dispose();
        _ui.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void A_picture_for_each_page_or_one_pdf()
    {
        _pages = 3;
        Assert.Equal(("Cells.png", "Exported"), Write("Cells", ExportKind.Picture));
        Assert.Equal(("Cells.pdf", "Exported"), Write("Cells", ExportKind.Pdf));
        Assert.Equal(["Cells-2.png", "Cells-3.png", "Cells.pdf", "Cells.png"], Files());
    }

    [Fact]
    public async Task The_pictures_can_be_read_and_are_what_was_drawn()
    {
        _pages = 2;
        Write("Cells", ExportKind.Picture);
        foreach (var (name, blue) in new[] { ("Cells.png", 10), ("Cells-2.png", 20) })
        {
            using var file = File.OpenRead(Path.Combine(_folder, name));
            var decoder = await BitmapDecoder.CreateAsync(file.AsRandomAccessStream());
            Assert.Equal((4u, 2u), (decoder.PixelWidth, decoder.PixelHeight));
            Assert.Equal(blue, (await decoder.GetPixelDataAsync()).DetachPixelData()[0]);
        }
    }

    [Fact]
    public void An_older_export_is_never_overwritten()
    {
        _pages = 2;
        Write("Cells", ExportKind.Picture);

        // Only its second page is in the way of the next.
        File.Move(Path.Combine(_folder, "Cells.png"), Path.Combine(_folder, "Mine.png"));
        File.WriteAllText(Path.Combine(_folder, "Cells-2.png"), "older");
        Assert.Equal("Cells (2).png", Write("Cells", ExportKind.Picture).Name);
        Assert.Equal("Cells (3).png", Write("Cells", ExportKind.Picture).Name);
        Assert.Equal("older", File.ReadAllText(Path.Combine(_folder, "Cells-2.png")));
    }

    [Theory]
    [InlineData("कोशिका की झिल्ली", "कोशिका की झिल्ली")]
    [InlineData("What is 3/4 of 8?", "What is 3 4 of 8")]
    [InlineData("  a: \"b\" <c>... ", "a b c")]
    [InlineData("CON", "Board of 1 January 2027")]
    [InlineData("", "Board of 1 January 2027")]
    public void The_name_is_the_title_without_what_Windows_forbids(string title, string name) => Assert.Equal(name + ".pdf", Write(title, ExportKind.Pdf).Name);

    [Theory]
    [InlineData(ExportKind.Picture, 0)]
    [InlineData(ExportKind.Picture, 1)]
    [InlineData(ExportKind.Pdf, 0)]
    public void A_full_disk_is_said_and_leaves_nothing(ExportKind kind, int filesThatFit)
    {
        _pages = 2;
        var made = 0;
        var exports = Exports(path => made++ < filesThatFit ? File.Create(path) : throw new IOException("full", unchecked((int)0x80070070)));
        Assert.Equal(new(null, "Disk full, not exported"), exports.Write(Board("Cells"), Chalk.Dark, kind));
        Assert.Empty(Files());
    }

    [Fact]
    public void A_folder_that_cannot_be_written_to_is_said()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_folder)!);
        File.WriteAllText(_folder, "a file in its place");
        try
        {
            Assert.Equal(new(null, "Not exported"), Exports().Write(Board("Cells"), Chalk.Dark, ExportKind.Pdf));
        }
        finally
        {
            File.Delete(_folder);
        }
    }

    [Fact]
    public void A_board_that_cannot_be_drawn_is_said()
    {
        _pages = 0;
        Assert.Equal((null, "Not exported"), Write("Cells", ExportKind.Pdf));
        Assert.Equal((null, "Not exported"), Write("Cells", ExportKind.Picture));
        Assert.Empty(Files());
    }

    [Theory]
    [InlineData(ExportKind.Picture)]
    [InlineData(ExportKind.Pdf)]
    public void Too_little_memory_is_said_and_leaves_nothing(ExportKind kind)
    {
        _fault = new OutOfMemoryException();
        Assert.Equal((null, "Not exported"), Write("Cells", kind));
        Assert.Empty(Files());
    }

    /// <summary>The first lacks memory, and then whoever is told of it does as well.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_export_stops_neither_the_next_nor_saving_nor_deleting(bool listenerFails)
    {
        using var ui = new OneThread();
        using var stage = StageWithKeeper(ui);
        var told = new List<Exported>();
        stage.Exported += e =>
        {
            told.Add(e);
            if (listenerFails && told.Count == 1)
            {
                throw new OutOfMemoryException();
            }
        };
        await stage.OpenAsync(Screen, null, TestContext.Current.CancellationToken).WaitAsync(Long, TestContext.Current.CancellationToken);
        ui.Do(() => stage.Current.Add(default, Writer.Teacher, new BoardText(BoardTextKind.Heading, "Cells")));
        _fault = new OutOfMemoryException();
        ui.Do(() => stage.Export(ExportKind.Pdf));
        Eventually(() => told.Count == 1);
        Assert.Equal(new(null, "Not exported"), told[0]);

        await stage.SaveAsync(isQuitting: false).WaitAsync(Long, TestContext.Current.CancellationToken);
        Assert.Single(Kept());
        _fault = null;
        ui.Do(() => stage.Export(ExportKind.Pdf));
        Eventually(() => told.Count == 2);
        Assert.Equal("Exported", told[1].Message);
        var isDeleted = false;
        await stage.ForgetAsync(() => isDeleted = true).WaitAsync(Long, TestContext.Current.CancellationToken);
        Assert.True(isDeleted);
    }

    /// <summary>Quitting waits only for some seconds, and the board is what the student would miss most.</summary>
    [Fact]
    public async Task The_board_is_saved_while_an_export_still_goes_on()
    {
        using var ui = new OneThread();
        using var stage = StageWithKeeper(ui);
        await stage.OpenAsync(Screen, null, TestContext.Current.CancellationToken).WaitAsync(Long, TestContext.Current.CancellationToken);
        ui.Do(() => stage.Current.Add(default, Writer.Teacher, new BoardText(BoardTextKind.Heading, "Cells")));
        _may.Reset();
        ui.Do(() => stage.Export(ExportKind.Pdf));
        var saving = stage.SaveAsync(isQuitting: true);
        Assert.True(SpinWait.SpinUntil(() => Kept().Length == 1, TimeSpan.FromSeconds(1.5)), "The board waited for the export.");
        Assert.False(saving.IsCompleted);
        _may.Set();
        await saving.WaitAsync(Long, TestContext.Current.CancellationToken);
        Assert.Equal(["Cells.pdf"], Files());
    }

    /// <summary>"Delete everything" finds them by this.</summary>
    [Fact]
    public void Each_file_says_inside_that_it_is_ours()
    {
        _pages = 2;
        Write("Cells", ExportKind.Picture);
        Write("Cells", ExportKind.Pdf);
        Assert.All(Files(), f => Assert.True(ExportMark.IsIn(Path.Combine(_folder, f)), f));
        File.WriteAllBytes(Path.Combine(_folder, "other.png"), PagePictureWithoutMark());
        File.WriteAllText(Path.Combine(_folder, "short.pdf"), "%PDF");
        Assert.False(ExportMark.IsIn(Path.Combine(_folder, "other.png")));
        Assert.False(ExportMark.IsIn(Path.Combine(_folder, "short.pdf")));
    }

    [Fact]
    public async Task The_button_is_there_when_there_is_something_to_export()
    {
        await Open();
        Assert.False(_window.CanExport);
        Add("One");
        Eventually(() => _window.CanExport);
        _stage.Undo();
        Eventually(() => !_window.CanExport);
        _ui.Do(() => _stage.Current.AddStroke(new([new(0, 0), new(5, 5)], Chalk.Dark.Student, 3), null));
        Eventually(() => _window.CanExport);
        _stage.StartNew();
        Eventually(() => !_window.CanExport);
    }

    [Fact]
    public async Task The_button_brings_the_choice_and_takes_it_away_and_so_does_Escape()
    {
        await Open("One");
        _ui.Do(_window.AskToExport);
        Assert.True(_window.AsksHowToExport);
        _ui.Do(_window.AskToExport);
        Eventually(() => !_window.AsksHowToExport);
        Assert.False(_stage.Escape());
        _ui.Do(_window.AskToExport);
        Assert.True(_stage.Escape());
        Eventually(() => !_window.AsksHowToExport);
        Assert.True(_stage.IsOpen);
        Assert.Empty(_drawn);
    }

    [Fact]
    public async Task The_choice_goes_with_the_board()
    {
        await Open("One");
        _ui.Do(_window.AskToExport);
        _stage.Close();
        Eventually(() => !_window.IsShown && !_window.AsksHowToExport);
        await Open();
        Assert.False(_window.AsksHowToExport);
        Assert.False(_stage.Escape());
    }

    [Fact]
    public async Task The_choice_exports_the_board_as_it_is_in_its_colours()
    {
        _settings.Save(_settings.Current with { LightBoard = true });
        await Open("One");
        _ui.Do(_window.AskToExport);
        _ui.Do(() => _window.ChooseExport(ExportKind.Pdf));
        Eventually(() => Told().Count == 1);
        Assert.False(_window.AsksHowToExport);
        Assert.Equal(("One.pdf", "Exported"), (Path.GetFileName(Told()[0].Path), Told()[0].Message));
        Assert.Equal(Chalk.Light, _drawn.Single().Chalk);
    }

    [Fact]
    public async Task An_open_text_box_is_kept_first()
    {
        await Open();
        _ui.Do(() =>
        {
            _stage.Tools.DoubleClick(new(300, 300));
            _stage.Tools.Text!.Typed = "My own words";
        });
        Add("One");
        _ui.Do(_window.AskToExport);
        Assert.Null(_ui.Get(() => _stage.Tools.Text));
        _ui.Do(() => _window.ChooseExport(ExportKind.Pdf));
        Eventually(() => Told().Count == 1);
        Assert.Contains(_drawn.Single().Board.Blocks, b => b.Content is BoardText { Text: "My own words" });
    }

    [Fact]
    public async Task The_board_can_be_changed_meanwhile_and_the_next_export_waits_for_the_first()
    {
        await Open("One");
        _may.Reset();
        _ui.Do(() => _window.ChooseExport(ExportKind.Picture));
        Eventually(() => Drawn() == 1);
        Add("Two");
        _ui.Do(() => _window.ChooseExport(ExportKind.Picture));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal((1, 0), (Drawn(), Told().Count));
        _may.Set();
        Eventually(() => Told().Count == 2);
        Assert.Equal([1, 2], _drawn.Select(d => d.Board.Blocks.Count));
        Assert.Equal(["One (2).png", "One.png"], Files());
    }

    [Fact]
    public async Task Quitting_waits_for_an_export()
    {
        await Open("One");
        _may.Reset();
        _ui.Do(() => _window.ChooseExport(ExportKind.Pdf));
        var saving = _stage.SaveAsync(isQuitting: true);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(saving.IsCompleted);
        _may.Set();
        await saving.WaitAsync(Long, TestContext.Current.CancellationToken);
        Assert.Equal(["One.pdf"], Files());
    }

    /// <summary>Or its files would come after the others were deleted.</summary>
    [Fact]
    public async Task Deleting_everything_waits_for_an_export()
    {
        await Open("One");
        _may.Reset();
        _ui.Do(() => _window.ChooseExport(ExportKind.Pdf));
        string[]? there = null;
        var forgetting = _stage.ForgetAsync(() => there = Files());
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Null(there);
        _may.Set();
        await forgetting.WaitAsync(Long, TestContext.Current.CancellationToken);
        Assert.Equal(["One.pdf"], there!);
    }

    private static BoardState Board(string title) =>
        new(Guid.NewGuid(), title, new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero), new(1536, 960), [new("b1", default, Writer.Teacher, new BoardText(BoardTextKind.Note, "x"))], [], []);

    private static byte[] PagePictureWithoutMark()
    {
        // The mark has 8 bytes before its words and ends in 4.
        var with = new PagePicture(4, 2, new byte[32]).Png();
        return [.. with.AsSpan(0, 33), .. with.AsSpan(33 + 8 + 9 + ExportMark.Words.Length + 4)];
    }

    private static void Eventually(Func<bool> happens) => Assert.True(SpinWait.SpinUntil(happens, Long), "It did not happen within 5 s.");

    private BoardExports Exports(Func<string, Stream>? create = null) => new(_folder, create)
    {
        Words = SomeWords.All, Draw = (board, chalk) =>
        {
            lock (_drawn)
            {
                _drawn.Add((board, chalk));
            }

            _may.Wait(Long);
            return Enumerable.Range(1, _pages + 1).TakeWhile(i => i <= _pages || (_fault is { } fault ? throw fault : false))
                .Select(i => new PagePicture(4, 2, [.. Enumerable.Repeat((byte)(i * 10), 32)]));
        },
    };

    private string[] Kept() => Directory.Exists(Path.Combine(_folder, "Boards")) ? Directory.GetFiles(Path.Combine(_folder, "Boards"), "*.sarvboard") : [];

    private BoardStage StageWithKeeper(OneThread ui) => new(ui.Queue, _settings, TimeProvider.System, _ => new StandInWindow { HasMotion = false })
    {
        Words = SomeWords.All, Exports = Exports(), Keeper = new(Path.Combine(_folder, "Boards"), TimeProvider.System) { Words = SomeWords.All },
    };

    private (string? Name, string Message) Write(string title, ExportKind kind)
    {
        var (path, message) = Exports().Write(Board(title), Chalk.Dark, kind);
        return (Path.GetFileName(path), message);
    }

    private async Task Open(params string[] notes)
    {
        await _stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        foreach (var note in notes)
        {
            Add(note);
        }
    }

    private void Add(string note) => _ui.Do(() => _stage.Current.Add(default, Writer.Teacher, new BoardText(BoardTextKind.Heading, note)));

    private int Drawn()
    {
        lock (_drawn)
        {
            return _drawn.Count;
        }
    }

    private List<Exported> Told()
    {
        lock (_told)
        {
            return [.. _told];
        }
    }

    private string[] Files() => Directory.Exists(_folder) ? [.. Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)] : [];
}
