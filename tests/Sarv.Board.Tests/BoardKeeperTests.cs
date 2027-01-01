// What is flushed here is small, and ends.
#pragma warning disable xUnit1051
using System.Diagnostics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Fakes;

namespace Sarv.Board.Tests;

public sealed class BoardKeeperTests : IDisposable
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "Sarv.Board.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly ManualTime _time = new();
    private readonly List<string> _told = [];
    private readonly BoardKeeper _keeper;
    private Func<string, Stream> _create = File.Create;
    private int _writes;

    /// <summary>What happens while the keeper waits for a file, and how long it waited.</summary>
    private Action _meanwhile = () => { };
    private TimeSpan _waited;

    public BoardKeeperTests()
    {
        _folder = Path.Combine(_root, "Boards");
        _keeper = Another();
        _keeper.Failed += _told.Add;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Written_once_after_many_quick_changes()
    {
        var board = New();
        for (var i = 0; i < 20; i++)
        {
            board.Add(default, Writer.Teacher, Note($"{i}"));
            _keeper.Keep(board.State);
            Advance(0.05);
        }

        Advance(1.9);
        Assert.Empty(Files());
        Advance(0.1);
        Assert.Equal(20, Read(Assert.Single(Files())).Blocks.Count);
        Advance(60);
        Assert.Equal(1, _writes);
    }

    [Fact]
    public async Task Closing_does_not_wait_for_the_two_seconds()
    {
        _keeper.Keep(With("Cells"));
        await _keeper.FlushAsync();
        Assert.Equal(["Cells.sarvboard"], Files());
        await _keeper.FlushAsync();
        Advance(60);
        Assert.Equal(1, _writes);
    }

    [Fact]
    public async Task What_did_not_change_is_not_written_again()
    {
        var board = With("Cells");
        _keeper.Keep(board);
        await _keeper.FlushAsync();
        _keeper.Keep(board);
        await _keeper.FlushAsync();
        Assert.Equal(1, _writes);

        // Also not when it was only opened.
        var later = Another();
        later.Keep(later.Open(FileOf("Cells")));
        await later.FlushAsync();
        Assert.Equal(1, _writes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    public async Task Broken_off_writing_leaves_the_old_file(int bytesThatFit)
    {
        var board = New();
        board.Add(default, Writer.Teacher, Heading("Cells"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();

        _create = path => new FullDisk(path, bytesThatFit);
        board.Add(default, Writer.Teacher, Note("More"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        Assert.Equal(["Cells.sarvboard"], Files());
        Assert.Single(Read("Cells.sarvboard").Blocks);
    }

    [Fact]
    public async Task A_full_disk_is_said_once_and_tried_again()
    {
        _create = path => new FullDisk(path, 0);
        var board = New();
        board.Add(default, Writer.Teacher, Heading("Cells"));
        _keeper.Keep(board.State);
        Advance(2);
        Assert.Equal(["Disk full"], _told);

        board.Add(default, Writer.Teacher, Note("More"));
        _keeper.Keep(board.State);
        Advance(2);
        await _keeper.FlushAsync();
        Assert.Single(_told);
        Assert.Empty(Files());

        // At closing, without another change.
        _create = File.Create;
        await _keeper.FlushAsync();
        Assert.Equal(2, Read("Cells.sarvboard").Blocks.Count);

        // It is news again after it went well.
        _create = _ => throw new UnauthorizedAccessException();
        board.Add(default, Writer.Teacher, Note("Even more"));
        _keeper.Keep(board.State);
        Advance(2);
        Assert.Equal(["Disk full", "Not kept"], _told);
    }

    [Fact]
    public async Task One_board_that_cannot_be_written_does_not_hold_up_another()
    {
        _create = path => path.Contains("Cells", StringComparison.Ordinal) ? throw new IOException() : File.Create(path);
        _keeper.Keep(With("Cells"));
        _keeper.Keep(With("Atoms"));
        await _keeper.FlushAsync();
        Assert.Equal(["Atoms.sarvboard"], Files());
    }

    [Fact]
    public async Task Empty_boards_are_not_kept()
    {
        var board = New();
        _keeper.Keep(board.State);
        board.AddTalk(new(true, "Why?"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        Assert.False(Directory.Exists(_folder));

        // But one that had something is written as it is now, and not left as it was.
        board.Add(default, Writer.Teacher, Note("Because"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        board.Undo();
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        Assert.Empty(Read(Assert.Single(Files())).Blocks);
    }

    [Fact]
    public async Task The_list_is_newest_first_and_leaves_out_damaged_ones_quietly()
    {
        foreach (var (title, day) in new[] { ("Atoms", 2), ("Cells", 3), ("Waves", 1), ("Secret", 4), ("Other", 5), ("Half", 6) })
        {
            _keeper.Keep(With(title));
            await _keeper.FlushAsync();
            File.SetLastWriteTimeUtc(FileOf(title), new(2027, 1, day));
        }

        Change(FileOf("Secret"), _ => [1, 2, 3]);
        Change(FileOf("Half"), b => b[..(b.Length / 2)]);
        Change(FileOf("Other"), _ => []);

        // From here on, everything is on this thread.
        using var log = new Lines();
        Assert.Equal(["Cells", "Atoms", "Waves"], _keeper.List().Select(b => b.Title));
        Assert.Equal(["Cells", "Atoms"], _keeper.List(2).Select(b => b.Title));
        Assert.Equal(new KeptBoard(FileOf("Cells"), "Cells", new(2027, 1, 3, 0, 0, 0, default), false), _keeper.List()[0]);

        Assert.Empty(_told);
        Assert.Equal(6, Files().Length);
        Assert.Equal(3, log.All.Count);
        Assert.All(log.All, l => Assert.DoesNotContain("Secret", l, StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_folder_the_list_is_empty() => Assert.Empty(_keeper.List());

    [Theory]
    [InlineData("AC/DC: what?", "AC DC what")]
    [InlineData("कोशिका और केंद्रक", "कोशिका और केंद्रक")]
    [InlineData("..\\..\\Cells", "Cells")]
    [InlineData("Ends with dots...", "Ends with dots")]
    [InlineData("con", "Board of 1 January 2027")]
    [InlineData("LPT1.x", "Board of 1 January 2027")]
    [InlineData("???", "Board of 1 January 2027")]
    public async Task Titles_make_safe_file_names(string title, string name)
    {
        _keeper.Keep(With(title));
        _keeper.Keep(With(title));
        await _keeper.FlushAsync();
        Assert.Equal([$"{name} (2).sarvboard", $"{name}.sarvboard"], Files());
        Assert.Equal([title, title], Another().List().Select(b => b.Title));
        Assert.Equal([title, title], Files().Select(f => Read(f).Title));
    }

    [Fact]
    public async Task Without_any_title_it_has_its_day()
    {
        var board = New();
        board.Add(default, Writer.Teacher, Note("A note"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        Assert.Equal("Board of 1 January 2027", Assert.Single(_keeper.List()).Title);
        Assert.Equal(["Board of 1 January 2027.sarvboard"], Files());

        // It can still get one from a heading.
        Assert.Equal("", Read(Files()[0]).Title);
    }

    [Fact]
    public async Task A_board_keeps_its_file_whatever_it_is_called_later()
    {
        var board = New();
        board.Add(default, Writer.Teacher, Heading("Cells"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        board.Rename("For Friday");
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        Assert.Equal("For Friday", Read(Assert.Single(Files())).Title);

        // Also in the next run.
        var later = Another();
        var again = new Blackboard(later.Open(FileOf("Cells")));
        again.Add(default, Writer.Student, Note("More"));
        later.Keep(again.State);
        await later.FlushAsync();
        Assert.Equal(["Cells.sarvboard"], Files());
        Assert.Equal(2, Read("Cells.sarvboard").Blocks.Count);
        Assert.Equal(FileOf("Cells"), later.PathOf(again.State.Id));
    }

    /// <summary>Two files with the same board in them: the student made a copy.</summary>
    [Fact]
    public async Task A_copy_of_a_board_is_a_board_of_its_own()
    {
        var board = With("Cells");
        _keeper.Keep(board);
        await _keeper.FlushAsync();
        File.Copy(FileOf("Cells"), FileOf("Cells - copy"));

        var copy = new Blackboard(_keeper.Open(FileOf("Cells - copy")));
        Assert.NotEqual(board.Id, copy.State.Id);
        copy.Add(default, Writer.Student, Note("Only here"));
        _keeper.Keep(copy.State);
        await _keeper.FlushAsync();
        Assert.Single(Read("Cells.sarvboard").Blocks);
        Assert.Equal(2, Read("Cells - copy.sarvboard").Blocks.Count);
    }

    /// <summary>The disk is full, or the student was quicker than the two seconds.</summary>
    [Fact]
    public async Task What_is_not_written_yet_is_opened_as_it_is_now()
    {
        var board = New();
        board.Add(default, Writer.Teacher, Heading("Cells"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        board.Add(default, Writer.Teacher, Note("More"));
        _keeper.Keep(board.State);
        Assert.Same(board.State, _keeper.Open(FileOf("Cells")));
    }

    [Fact]
    public void A_damaged_board_says_so_when_it_is_opened()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(FileOf("Cells"), [1, 2, 3]);
        Assert.Throws<InvalidDataException>(() => _keeper.Open(FileOf("Cells")));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(FileOf("Cells")));
    }

    [Fact]
    public async Task Leftovers_go_at_the_start_and_nothing_else()
    {
        Directory.CreateDirectory(_folder);
        foreach (var name in new[] { "Cells.sarvboard", "Cells.sarvboard.part", "film.part", "notes.txt" })
        {
            File.WriteAllText(Path.Combine(_folder, name), "x");
        }

        await Another().FlushAsync();
        Assert.Equal(["Cells.sarvboard", "film.part", "notes.txt"], Files());
    }

    [Fact]
    public async Task Once_everything_is_forgotten_nothing_is_written_any_more()
    {
        var board = New();
        board.Add(default, Writer.Teacher, Heading("Cells"));
        _keeper.Keep(board.State);
        await _keeper.ForgetAsync(() => { });
        Advance(10);

        // The board may still be on its way out.
        board.Add(default, Writer.Teacher, Note("More"));
        _keeper.Keep(board.State);
        Advance(10);
        await _keeper.FlushAsync();
        Assert.Equal(0, _writes);

        _keeper.Keep(With("Atoms"));
        await _keeper.FlushAsync();
        Assert.Equal(["Atoms.sarvboard"], Files());
    }

    [Fact]
    public async Task Forgetting_waits_for_the_write_that_goes_on()
    {
        using var isWriting = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        _create = path =>
        {
            isWriting.Set();
            goOn.Wait(Long);
            return File.Create(path);
        };
        _keeper.Keep(With("Cells"));
        var writing = _keeper.FlushAsync();
        Assert.True(isWriting.Wait(Long));
        var isDeleted = false;
        var forgetting = _keeper.ForgetAsync(() => isDeleted = true);
        await Task.Delay(50);
        Assert.False(forgetting.IsCompleted || isDeleted);
        goOn.Set();
        await forgetting.WaitAsync(Long);
        await writing.WaitAsync(Long);
        Assert.True(isDeleted);

        // Nobody wants it any more.
        Assert.Empty(Files());
    }

    /// <summary>The student opens one, or begins one, just before the files go.</summary>
    [Fact]
    public async Task Nothing_of_a_deleted_board_comes_back()
    {
        _keeper.Keep(With("Cells"));
        await _keeper.FlushAsync();
        var (opened, begun) = (New(), New());
        await _keeper.ForgetAsync(() =>
        {
            opened = new(_keeper.Open(FileOf("Cells")));
            begun.Add(default, Writer.Teacher, Heading("Atoms"));
            _keeper.Keep(begun.State);
            _keeper.FlushAsync().Wait(Long);
            Advance(20);
            foreach (var file in Files())
            {
                File.Delete(Path.Combine(_folder, file));
            }
        });
        foreach (var board in new[] { opened, begun })
        {
            board.Add(default, Writer.Student, Note("More"));
            _keeper.Keep(board.State);
        }

        Advance(20);
        await _keeper.FlushAsync();
        Assert.Empty(Files());
        Assert.Equal(1, _writes);

        // The next one is kept as ever.
        _keeper.Keep(With("Waves"));
        Advance(2);
        Assert.Equal(["Waves.sarvboard"], Files());
    }

    /// <summary>Two blocks, of which another version of the app wrote one.</summary>
    [Fact]
    public async Task What_cannot_be_read_whole_is_opened_as_a_copy()
    {
        var board = New();
        board.Add(default, Writer.Teacher, Heading("Cells"));
        Directory.CreateDirectory(_folder);
        using (var to = File.Create(FileOf("Cells")))
        {
            BoardFile.Write(to, board.State with { Blocks = [.. board.State.Blocks, new("b2", default, Writer.Teacher, Note(""))] });
        }

        var before = File.ReadAllBytes(FileOf("Cells"));
        var copy = new Blackboard(_keeper.Open(FileOf("Cells")));
        Assert.NotEqual(board.State.Id, copy.State.Id);
        _keeper.Keep(copy.State);
        await _keeper.FlushAsync();
        Assert.Equal(["Cells.sarvboard"], Files());

        copy.Add(default, Writer.Student, Note("More"));
        _keeper.Keep(copy.State);
        await _keeper.FlushAsync();
        Assert.Equal(["Cells (2).sarvboard", "Cells.sarvboard"], Files());
        Assert.Equal(before, File.ReadAllBytes(FileOf("Cells")));
        Assert.Equal(2, Read("Cells (2).sarvboard").Blocks.Count);
    }

    [Fact]
    public void Changes_that_go_on_are_written_after_ten_seconds()
    {
        var board = New();
        for (var i = 0; i < 10; i++)
        {
            board.Add(default, Writer.Teacher, Note($"{i}"));
            _keeper.Keep(board.State);
            Assert.Empty(Files());
            Advance(1);
        }

        Assert.Equal(10, Read(Assert.Single(Files())).Blocks.Count);

        // And ten seconds again from the next one on.
        for (var i = 0; i < 9; i++)
        {
            Advance(1);
            board.Add(default, Writer.Teacher, Note($"{i}"));
            _keeper.Keep(board.State);
        }

        Assert.Equal(1, _writes);
        Advance(2);
        Assert.Equal(2, _writes);
    }

    [Fact]
    public void After_a_failure_a_change_waits_again()
    {
        _create = path => new FullDisk(path, 0);
        var board = New();
        board.Add(default, Writer.Teacher, Heading("Cells"));
        _keeper.Keep(board.State);
        Advance(30);
        Assert.Equal(1, _writes);
        board.Add(default, Writer.Teacher, Note("More"));
        _keeper.Keep(board.State);
        Advance(1.9);
        Assert.Equal(1, _writes);
        Advance(0.1);
        Assert.Equal(2, _writes);
    }

    [Fact]
    public async Task A_file_that_is_held_for_a_moment_is_no_failure()
    {
        var board = await Kept("Cells");
        var held = Held("Cells");
        var waits = 0;
        _meanwhile = () =>
        {
            if (++waits == 3)
            {
                held.Dispose();
            }
        };
        board.Add(default, Writer.Teacher, Note("More"));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        Assert.Equal(3, waits);
        Assert.Empty(_told);
        Assert.Equal(["Cells.sarvboard"], Files());
        Assert.Equal(2, Read("Cells.sarvboard").Blocks.Count);
    }

    [Theory]
    [InlineData(false, 0.8, 1.2)]
    [InlineData(true, 0.1, 0.4)]
    public async Task A_file_that_stays_held_is_tried_again_later(bool isQuitting, double shortest, double longest)
    {
        var board = await Kept("Cells");
        using (Held("Cells"))
        {
            board.Add(default, Writer.Teacher, Note("More"));
            _keeper.Keep(board.State);
            await _keeper.FlushAsync(isQuitting);
            Assert.InRange(_waited.TotalSeconds, shortest, longest);
            Assert.Equal(["Not kept"], _told);
            Assert.Single(Read("Cells.sarvboard").Blocks);
        }

        // The finished file only has to take its place.
        Assert.Equal(2, _writes);
        await _keeper.FlushAsync();
        Assert.Equal(2, _writes);
        Assert.Equal(["Cells.sarvboard"], Files());
        Assert.Equal(2, Read("Cells.sarvboard").Blocks.Count);
    }

    /// <summary>
    /// The end of a zip is small, and is written also after something large did not fit. So nobody can see at the file
    /// whether it is whole.
    /// </summary>
    [Fact]
    public async Task A_leftover_that_looks_finished_never_takes_the_place_of_a_board()
    {
        await Kept("Cells");
        var before = File.ReadAllBytes(FileOf("Cells"));
        var leftover = FileOf("Cells") + ".part";
        BreakOff(leftover);
        File.SetLastWriteTimeUtc(leftover, File.GetLastWriteTimeUtc(FileOf("Cells")).AddMinutes(1));

        var later = Another();
        Assert.Single(later.List());
        Assert.Equal(["Cells.sarvboard"], Files());
        Assert.Equal(before, File.ReadAllBytes(FileOf("Cells")));
        Assert.Single(later.Open(FileOf("Cells")).Blocks);
    }

    /// <summary>The disk is full, and a virus scanner looks at the broken file, so that it cannot be removed.</summary>
    [Fact]
    public async Task A_broken_file_that_cannot_be_removed_is_not_used_for_the_next_try()
    {
        var board = await Kept("Cells");
        var leftover = FileOf("Cells") + ".part";
        FileStream? scanner = null;
        _create = path =>
        {
            var file = new FullDisk(path, 5000);
            scanner = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return file;
        };
        var block = board.Add(default, Writer.Student, Large);
        board.SetPicture(block.Id, Large, TooLarge);
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        scanner!.Dispose();
        Assert.Equal(["Disk full"], _told);
        Assert.Single(Read("Cells.sarvboard").Blocks);
        LooksFinished(leftover);

        _create = File.Create;
        await _keeper.FlushAsync();
        Assert.Equal(3, _writes);
        Assert.Equal(["Cells.sarvboard"], Files());
        Assert.Equal(TooLarge.Png, Read("Cells.sarvboard").Blocks[1].Picture?.Png);
    }

    /// <summary>It was being read while the files went, and is there only after that.</summary>
    [Fact]
    public async Task What_was_being_opened_while_everything_was_deleted_does_not_come_back()
    {
        Directory.CreateDirectory(_root);
        var drawing = Path.Combine(_root, "today.sarv");
        using (var to = File.Create(drawing))
        {
            SavedDrawingFile.Write(to, new(_time.GetUtcNow(), [new([1], 1920, 1200, [])]));
        }

        using var isReading = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var keeper = new BoardKeeper(_folder, _time)
        {
            Words = SomeWords.All, Drawings = _root, Draw = page =>
            {
                isReading.Set();
                goOn.Wait(Long);
                return page.Png;
            },
        };
        Task<BoardState>? opening = null;
        await keeper.ForgetAsync(() =>
        {
            opening = Task.Run(() => keeper.Open(drawing));
            Assert.True(isReading.Wait(Long));
            File.Delete(drawing);
        });
        goOn.Set();

        // The student is told, instead of getting a board that is not kept.
        await Assert.ThrowsAsync<FileNotFoundException>(() => opening!.WaitAsync(Long));
    }

    [Fact]
    public async Task The_screen_picture_is_only_kept_when_chosen()
    {
        using var ui = new OneThread();
        using var stage = new BoardStage(ui.Queue, new FakeSettings(), _time, _ => new StandInWindow()) { Words = SomeWords.All, Keeper = _keeper };
        var screen = new MonitorInfo("one", new(0, 0, 1920, 1200), 1.25, true);
        await stage.OpenAsync(screen, new ScreenPicture(new([], 1, 1), new(screen.Bounds, 1, 1), screen, new(new byte[1], 1, 1), [], Task.FromResult<byte[]>([1, 2, 3])), default)
            .WaitAsync(Long);
        ui.Do(() => stage.Current.Add(default, Writer.Student, Heading("Cells")));
        await _keeper.FlushAsync();
        Assert.All(Read("Cells.sarvboard").Blocks, b => Assert.Null(b.Picture));
        Assert.Single(Read("Cells.sarvboard").Blocks);

        stage.KeepScreen();
        Assert.True(SpinWait.SpinUntil(() => stage.Sight.Blocks.Count == 2, Long));
        await _keeper.FlushAsync();
        Assert.Equal([1, 2, 3], Read("Cells.sarvboard").Blocks[1].Picture?.Png);
    }

    [Fact]
    public async Task A_saved_drawing_opens_as_a_picture_on_a_board()
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "2026-12-31 22.15.04.sarv");
        var at = new DateTimeOffset(2026, 12, 31, 22, 15, 4, TimeSpan.Zero);
        using (var to = File.Create(file))
        {
            SavedDrawingFile.Write(to, new(at, [new([1], 1920, 1200, []), new([2], 100, 50, [new WrittenText("x", new(1, 2))])]));
        }

        _keeper.Keep(With("Cells"));
        await _keeper.FlushAsync();
        File.SetLastWriteTimeUtc(FileOf("Cells"), at.UtcDateTime.AddDays(-1));
        Assert.Equal([new(file, "Drawing", at, true), new(FileOf("Cells"), "Cells", at.AddDays(-1), false)], _keeper.List());

        var board = _keeper.Open(file, new(1000, 800));
        Assert.Equal(new SizeD(1000, 800), board.Page);
        Assert.Equal(
            [(1920, 1200, "", "Your screen"), (100, 50, "", "Your screen")],
            board.Blocks.Select(b => (b.Picture!.Width, b.Picture.Height, b.Picture.Credit, ((Picture)b.Content).Caption)));

        // With the drawings on them.
        Assert.Equal([[1, 0], [2, 1]], board.Blocks.Select(b => b.Picture!.Png));

        // Looking at it makes no file. From the first change on it is kept as any other, and the drawing stays.
        _keeper.Keep(board);
        await _keeper.FlushAsync();
        Assert.Single(Files());
        var changed = new Blackboard(board);
        changed.Add(default, Writer.Student, Heading("From yesterday"));
        _keeper.Keep(changed.State);
        await _keeper.FlushAsync();
        Assert.Equal(3, Read("From yesterday.sarvboard").Blocks.Count);
        Assert.True(File.Exists(file));
    }

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private static BoardText Heading(string text) => new(BoardTextKind.Heading, text);

    private static readonly Picture Large = new("large", "Large");

    private static readonly PictureData TooLarge = new(new byte[100_000], 400, 300, "", null);

    /// <summary>Leaves what a full disk leaves of a board with a large picture.</summary>
    private static void BreakOff(string path)
    {
        var board = new BoardState(
            Guid.NewGuid(), "Cells", default, new(1536, 960), [new("b1", default, Writer.Student, Large) { Picture = TooLarge }], [], []);
        using (var to = new FullDisk(path, 5000))
        {
            Assert.Throws<IOException>(() => BoardFile.Write(to, board));
        }

        LooksFinished(path);
    }

    private static void LooksFinished(string path)
    {
        using var from = File.OpenRead(path);
        Assert.Equal("Cells", BoardFile.ReadHead(from).Title);
    }

    private static void Change(string file, Func<byte[], byte[]> change)
    {
        var at = File.GetLastWriteTimeUtc(file);
        File.WriteAllBytes(file, change(File.ReadAllBytes(file)));
        File.SetLastWriteTimeUtc(file, at);
    }

    private BoardKeeper Another() => new(_folder, _time, path =>
    {
        _writes++;
        return _create(path);
    }) { Words = SomeWords.All, Drawings = _root, Wait = Wait, Draw = page => [.. page.Png, (byte)page.Commands.Count] };

    private void Wait(TimeSpan time)
    {
        _waited += time;
        _meanwhile();
    }

    /// <summary>As a virus scanner or a sync program holds it.</summary>
    private FileStream Held(string title) => new(FileOf(title), FileMode.Open, FileAccess.Read, FileShare.Read);

    private Blackboard New() => new(new(Guid.NewGuid(), "", _time.GetUtcNow(), new(1536, 960), [], [], []));

    private BoardState With(string heading)
    {
        var board = New();
        board.Add(default, Writer.Teacher, Heading(heading));
        return board.State;
    }

    private async Task<Blackboard> Kept(string heading)
    {
        var board = New();
        board.Add(default, Writer.Teacher, Heading(heading));
        _keeper.Keep(board.State);
        await _keeper.FlushAsync();
        return board;
    }

    private void Advance(double seconds) => _time.Advance(TimeSpan.FromSeconds(seconds));

    private string FileOf(string name) => Path.Combine(_folder, name + ".sarvboard");

    private string[] Files() => Directory.Exists(_folder) ? [.. Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)] : [];

    private BoardState Read(string name)
    {
        using var file = File.OpenRead(Path.Combine(_folder, name));
        return BoardFile.Read(file);
    }

    /// <summary>The file comes into being, as on a real full disk, and then not everything fits. What is small still may.</summary>
    private sealed class FullDisk(string path, int fits) : FileStream(path, FileMode.Create)
    {
        private const int DiskIsFull = unchecked((int)0x80070070);
        private int _left = fits;

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (buffer.Length > _left)
            {
                throw new IOException("There is not enough space on the disk.", DiskIsFull);
            }

            _left -= buffer.Length;
            // The other Write of a class made from FileStream ends here again.
            base.Write(buffer.ToArray(), 0, buffer.Length);
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    }

    /// <summary>What goes to the log.</summary>
    private sealed class Lines : TraceListener
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;

        public Lines() => Trace.Listeners.Add(this);

        public List<string> All { get; } = [];

        public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
        {
            // Other tests write at the same time.
            if (Environment.CurrentManagedThreadId == _thread)
            {
                All.Add(message!);
            }
        }

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
        }

        protected override void Dispose(bool disposing)
        {
            Trace.Listeners.Remove(this);
            base.Dispose(disposing);
        }
    }
}
