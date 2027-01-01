// What is flushed here is small, and ends.
#pragma warning disable xUnit1051
using System.Diagnostics;
using Sarv.Board.Pictures;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Fakes;

namespace Sarv.Board.Tests;

/// <summary>The board together with its files: what is kept when, the list, and coming back to an older board.</summary>
public sealed class BoardListTests : IDisposable
{
    private static readonly MonitorInfo Screen = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1200), 1.25, true);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);
    private static readonly Picture Cell = new("Plant cell", "A plant cell");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "Sarv.Board.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly ManualTime _time = new();
    private readonly FakeSettings _settings = new();
    private readonly OneThread _ui = new();
    private readonly StandInWindow _window = new() { HasMotion = false };
    private readonly StandInPictures _pictures = new();
    private readonly BoardKeeper _keeper;
    private readonly BoardStage _stage;

    public BoardListTests()
    {
        _folder = Path.Combine(_root, "Boards");
        _keeper = Keeper();
        _stage = Stage(_pictures);
    }

    public void Dispose()
    {
        _stage.Dispose();
        _ui.Dispose();
        _keeper.FlushAsync().Wait(Long);
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Every_change_is_kept_two_seconds_later()
    {
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        _stage.AddTalk(new(true, "Why?"));
        _ui.Do(() => { });
        Assert.Empty(Files());
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal((1, 1), (Read("Cells").Blocks.Count, Read("Cells").Talk.Count));
    }

    [Fact]
    public async Task A_closed_board_is_kept_at_once()
    {
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        _stage.Close();
        Eventually(() => Files().SequenceEqual(["Cells.sarvboard"]));
    }

    [Fact]
    public async Task A_board_that_gives_way_to_a_new_one_is_kept_at_once()
    {
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        _stage.AddTalk(new(true, "Why?"));
        _stage.StartNew();
        Eventually(() => Files().SequenceEqual(["Cells.sarvboard"]));
        Assert.Single(Read("Cells").Talk);
        Assert.Empty(_stage.Sight.Blocks);
    }

    [Fact]
    public async Task The_button_brings_the_list_and_takes_it_away()
    {
        await Keep("Atoms", "Cells");
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Of now")));
        _window.AskForList();
        Eventually(() => _window.List is { HasMore: false, Problem: null });

        // The board of now is in it, although its two seconds are not over.
        Assert.Equal(["Of now", "Cells", "Atoms"], _window.List!.Boards.Select(b => b.Title));
        Assert.Equal(FileOf("Of now"), _window.List.Current);

        _window.AskForList();
        Eventually(() => _window.List is null);
        Assert.False(_stage.HideList());
        _window.AskForList();
        Eventually(() => _window.List is not null);
        Assert.True(_stage.HideList());
        Eventually(() => _window.List is null);
        Assert.True(_stage.IsOpen);
    }

    [Fact]
    public async Task The_newest_fifty_come_first_and_more_when_asked()
    {
        await Keep([.. Enumerable.Range(0, 120).Select(i => $"Board {i:D3}")]);
        await Open();
        _window.AskForList();
        Eventually(() => _window.List is { Boards.Count: 50, HasMore: true });
        Assert.Equal("Board 119", _window.List!.Boards[0].Title);
        _window.AskForMore();
        Eventually(() => _window.List is { Boards.Count: 100, HasMore: true });
        _window.AskForMore();
        Eventually(() => _window.List is { Boards.Count: 120, HasMore: false });

        // The next time it is short again.
        _stage.HideList();
        _window.AskForList();
        Eventually(() => _window.List is { Boards.Count: 50 });
    }

    [Fact]
    public async Task From_the_island_the_board_opens_with_its_list()
    {
        await Keep("Cells");
        await _stage.OpenListAsync(Screen, default).WaitAsync(Long);
        Assert.True(_stage.IsOpen);
        Assert.False(_stage.CanKeepScreen);
        Eventually(() => _window.List is { Boards.Count: 1 });

        // It goes with the board, and does not come back by itself.
        _stage.Close();
        Eventually(() => !_window.IsShown && _window.List is null);
        await Open();
        await Task.Delay(50);
        Assert.Null(_window.List);
    }

    [Fact]
    public async Task The_list_over_an_open_board_leaves_the_picture_of_the_screen()
    {
        await _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long);
        await _stage.OpenListAsync(Screen, default).WaitAsync(Long);
        Eventually(() => _window.List is not null);
        Assert.True(_stage.CanKeepScreen);
    }

    [Fact]
    public async Task An_older_board_comes_back_as_it_was()
    {
        var old = new Blackboard(Empty());
        old.Add(default, Writer.Teacher, Heading("Cells"));
        old.Add(default, Writer.Student, Note("Mine"));
        old.Pin("b2", new(700, 300));
        old.AddStroke(new([new(1, 2), new(3, 4)], "#FFFFFF", 3), "b1");
        old.AddTalk(new(true, "What is a cell?"));
        await Keep(old.State);
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Of now")));

        var writing = _stage.WriteAsync(Guid.NewGuid(), Note("Not finished"), default);
        await Choose("Cells");
        Eventually(() => _window.Shown?.Blocks is [{ Block.Content: BoardText { Text: "Cells" } }, _]);
        Assert.Equal(old.State.Id, _stage.Sight.Id);
        await writing.WaitAsync(Long);

        // Nothing of it is written by hand once more.
        Assert.All(_window.Shown!.Blocks, b => Assert.Null(b.Since));
        Assert.DoesNotContain(_window.Frames, f => f.Blocks is [{ Block.Content: BoardText { Text: "Cells" }, Since: not null }, ..]);
        Assert.Equal([new(true, "What is a cell?")], _stage.Sight.Talk);
        Assert.Equal(("Cells", new Pt(700, 300)), (_stage.Sight.Title, _stage.Current.State.Blocks[1].PinnedAt));
        Assert.Null(_window.List);

        // Its steps begin anew.
        _stage.Undo();
        Assert.Equal(2, _ui.Get(() => _stage.Current.State.Blocks.Count));

        // The one before was kept, and this one goes on in its own file.
        Eventually(() => Files().Length == 2);
        Assert.Equal(2, Read("Of now").Blocks.Count);
        await _stage.WriteAsync(Guid.NewGuid(), Note("More"), new(true));
        Do(board => board.Add(default, Writer.Teacher, Note("More")));
        await _keeper.FlushAsync();
        Assert.Equal((2, 3), (Files().Length, Read("Cells").Blocks.Count));
    }

    [Fact]
    public async Task Looking_at_an_older_board_does_not_make_it_the_newest()
    {
        await Keep("Atoms", "Cells");
        var before = File.GetLastWriteTimeUtc(FileOf("Atoms"));
        await Open();
        await Choose("Atoms");
        Eventually(() => _stage.Sight.Title == "Atoms");
        _stage.Close();
        Eventually(() => !_window.IsShown);
        await _keeper.FlushAsync();
        Assert.Equal(before, File.GetLastWriteTimeUtc(FileOf("Atoms")));
    }

    /// <summary>An answer that goes on would be written on the board that comes.</summary>
    [Fact]
    public async Task The_answer_is_over_before_another_board_comes()
    {
        await Keep("Cells");
        await Open();
        var (asked, over) = (new TaskCompletionSource(), new TaskCompletionSource());
        _stage.EndsAnswer = () =>
        {
            asked.SetResult();
            return over.Task;
        };
        await Choose("Cells");
        await asked.Task.WaitAsync(Long);
        await Task.Delay(50);
        _stage.AddTalk(new(false, "The last sentence."));
        Assert.Equal("", _stage.Sight.Title);
        over.SetResult();
        Eventually(() => _stage.Sight.Title == "Cells");
        Assert.Empty(_stage.Sight.Talk);
    }

    [Fact]
    public async Task Whoever_closes_the_list_gets_no_other_board()
    {
        await Keep("Cells");
        await Open();
        var (asked, over) = (new TaskCompletionSource(), new TaskCompletionSource());
        _stage.EndsAnswer = () =>
        {
            asked.SetResult();
            return over.Task;
        };
        await Choose("Cells");
        await asked.Task.WaitAsync(Long);
        _stage.HideList();
        over.SetResult();
        await Task.Delay(50);
        Assert.Equal("", _ui.Get(() => _stage.Sight.Title));
    }

    [Fact]
    public async Task The_board_that_is_open_stays_when_it_is_chosen()
    {
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        await Choose("Cells");
        Eventually(() => _window.List is null);
        _stage.Undo();
        Eventually(() => _stage.Sight.Blocks.Count == 0);
    }

    [Fact]
    public async Task Of_two_chosen_boards_the_last_one_comes()
    {
        await Keep("Atoms", "Cells");
        await Open();
        _window.AskForList();
        Eventually(() => _window.List is not null);
        var (cells, atoms) = (_window.List!.Boards[0], _window.List.Boards[1]);
        var seen = new System.Collections.Concurrent.ConcurrentQueue<string>();
        _stage.Changed += () =>
        {
            if (_stage.Sight.Title is { Length: > 0 } title)
            {
                seen.Enqueue(title);
            }
        };
        _ui.Do(() =>
        {
            _window.Choose(cells);
            _window.Choose(atoms);
        });
        Eventually(() => _stage.Sight.Title == "Atoms" && _window.List is null);
        await Task.Delay(50);
        Assert.Equal(["Atoms"], seen.Distinct());
    }

    [Fact]
    public async Task A_board_that_cannot_be_opened_is_said_and_the_one_of_now_stays()
    {
        await Keep("Cells");
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Of now")));
        var hasEnded = false;
        _stage.EndsAnswer = () =>
        {
            hasEnded = true;
            return Task.CompletedTask;
        };
        _window.AskForList();
        Eventually(() => _window.List is not null);
        var cells = _window.List!.Boards.Single(b => b.Title == "Cells");
        File.WriteAllBytes(cells.Path, [1, 2, 3]);
        _window.Choose(cells);
        Eventually(() => _window.List is { Problem: "Cannot be opened" });
        Assert.Equal("Of now", _stage.Sight.Title);
        Assert.False(hasEnded);
        Assert.Equal(3, new FileInfo(cells.Path).Length);
    }

    /// <summary>It was left while the picture was looked for.</summary>
    [Fact]
    public async Task A_picture_that_never_came_is_looked_for_again()
    {
        await Open();
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        await _stage.WriteAsync(Guid.NewGuid(), Cell, new(true));
        _ = _stage.WriteAsync(Guid.NewGuid(), Cell, default);
        Assert.Equal("Plant cell", _pictures[0].For);
        _stage.StartNew();
        Eventually(() => Files().Length == 1);

        await Choose("Cells");
        _pictures[1].Answer.SetResult(new([7], 10, 4, "Name, CC0", null));
        Eventually(() => _stage.Current.State.Blocks is [_, { Picture.Png: [7] }]);
        await _keeper.FlushAsync();
        Assert.Equal([7], Read("Cells").Blocks[1].Picture?.Png);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_pictures_off_one_that_never_came_becomes_its_caption(bool hasFinder)
    {
        var board = new Blackboard(Empty());
        board.Add(default, Writer.Teacher, Heading("Cells"));
        board.Add(default, Writer.Teacher, Cell);
        await Keep(board.State);
        _settings.Save(_settings.Current with { Pictures = !hasFinder });
        using var stage = Stage(hasFinder ? _pictures : null);
        await stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        await Choose("Cells");
        Eventually(() => stage.Current.State.Blocks is [_, { Content: BoardText { Text: "A plant cell" } }]);
        Assert.Equal(0, _pictures.Count);
    }

    [Fact]
    public async Task A_saved_drawing_comes_on_a_board_as_large_as_the_window()
    {
        Directory.CreateDirectory(_root);
        using (var to = File.Create(Path.Combine(_root, "today.sarv")))
        {
            SavedDrawingFile.Write(to, new(_time.GetUtcNow(), [new([1], 1920, 1200, []), new([2], 1920, 1200, [])]));
        }

        await Open();
        await Choose("Drawing");
        Eventually(() => _stage.Current.State.Blocks.Count == 2);
        Assert.Equal(new SizeD(1536, 960), _stage.Current.State.Page);
        Assert.Equal(1, _stage.View.Camera.Zoom);
        Assert.Empty(Files());
        Do(board => board.Add(default, Writer.Student, Heading("From today")));
        await _keeper.FlushAsync();
        Assert.Equal(3, Read("From today").Blocks.Count);
    }

    [Fact]
    public async Task A_board_of_another_monitor_fits_the_window()
    {
        var board = new Blackboard(Empty() with { Page = new(3072, 1920) });
        board.Add(default, Writer.Teacher, Heading("Cells"));
        await Keep(board.State);
        await Open();
        await Choose("Cells");
        Eventually(() => _stage.Sight.Title == "Cells");
        Eventually(() => _stage.View.Camera is { Zoom: 0.5, Y: 0 });
    }

    [Fact]
    public async Task The_button_for_the_screen_is_there_as_long_as_there_is_something_to_keep()
    {
        await _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long);
        Eventually(() => _window.CanKeepScreen);

        // Also on an older board: perhaps the student opened it for that.
        await Keep("Cells");
        await Choose("Cells");
        Eventually(() => _stage.Sight.Title == "Cells");
        Assert.True(_window.CanKeepScreen);
        _window.AskToKeepScreen();
        Eventually(() => !_window.CanKeepScreen && _stage.Sight.Blocks.Count == 2);
        await _keeper.FlushAsync();
        Assert.Equal([1, 2, 3], Read("Cells").Blocks[1].Picture?.Png);
    }

    [Fact]
    public async Task A_kept_screen_comes_into_sight()
    {
        await _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long);

        // Two columns of seven blocks on each page.
        Do(board => Enumerable.Range(0, 14).ToList().ForEach(i => board.Add(default, Writer.Teacher, Note($"{i}"))));
        _stage.View.Pan(0, 100);
        _stage.KeepScreen();
        Eventually(() => _stage.Sight.Blocks.Count == 15 && _stage.View.Camera.Y == 960);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_screen_goes_to_its_board_although_that_has_left(bool isCleared)
    {
        await Keep("Atoms");
        var png = new TaskCompletionSource<byte[]>();
        await _stage.OpenAsync(Screen, Seen(png.Task), default).WaitAsync(Long);
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        _stage.KeepScreen();
        if (isCleared)
        {
            _stage.StartNew();
            Eventually(() => _stage.Sight.Blocks.Count == 0);
        }
        else
        {
            await Choose("Atoms");
            Eventually(() => _stage.Sight.Title == "Atoms");
        }

        var blocks = _stage.Sight.Blocks.Count;
        png.SetResult([1, 2, 3]);
        await _stage.SaveAsync(false).WaitAsync(Long);
        Assert.Equal([1, 2, 3], Read("Cells").Blocks[1].Picture?.Png);
        Assert.Equal(blocks, _stage.Sight.Blocks.Count);
        Assert.Single(Read("Atoms").Blocks);
    }

    [Fact]
    public async Task Quitting_waits_for_a_screen_that_is_on_its_way()
    {
        var png = new TaskCompletionSource<byte[]>();
        await _stage.OpenAsync(Screen, Seen(png.Task), default).WaitAsync(Long);
        _stage.KeepScreen();

        // As the teacher does when Sarv quits.
        _stage.StartNew();
        _stage.Close();
        var saving = _stage.SaveAsync(true);
        await Task.Delay(50);
        Assert.False(saving.IsCompleted);
        png.SetResult([1, 2, 3]);
        await saving.WaitAsync(Long);
        Assert.Equal([1, 2, 3], Assert.Single(Read("Board of 1 January 2027").Blocks).Picture?.Png);
    }

    /// <summary>But not for ever: everything else is to be saved too.</summary>
    [Fact]
    public async Task A_screen_that_never_comes_does_not_hold_up_the_others()
    {
        await _stage.OpenAsync(Screen, Seen(new TaskCompletionSource<byte[]>().Task), default).WaitAsync(Long);
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        _stage.KeepScreen();
        var saving = _stage.SaveAsync(true);
        for (var i = 0; i < 100 && !saving.IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(0.1));
            await Task.Delay(10);
        }

        Assert.True(saving.IsCompleted);
        Assert.Single(Read("Cells").Blocks);
    }

    /// <summary>Its file was read already when the picture came.</summary>
    [Fact]
    public async Task A_screen_is_there_when_its_board_comes_back()
    {
        await Keep("Atoms");
        var png = new TaskCompletionSource<byte[]>();
        await _stage.OpenAsync(Screen, Seen(png.Task), default).WaitAsync(Long);
        Do(board => board.Add(default, Writer.Teacher, Heading("Cells")));
        _stage.KeepScreen();
        await Choose("Atoms");
        Eventually(() => _stage.Sight.Title == "Atoms");
        _stage.EndsAnswer = async () =>
        {
            png.TrySetResult([1, 2, 3]);
            await Task.Delay(200);
        };
        await Choose("Cells");
        Eventually(() => _stage.Sight.Title == "Cells");
        await _stage.SaveAsync(false).WaitAsync(Long);
        Assert.Equal(2, _stage.Sight.Blocks.Count);
        Assert.Equal(2, Read("Cells").Blocks.Count);
    }

    [Fact]
    public async Task A_screen_does_not_come_back_after_everything_was_deleted()
    {
        var png = new TaskCompletionSource<byte[]>();
        await _stage.OpenAsync(Screen, Seen(png.Task), default).WaitAsync(Long);
        _stage.KeepScreen();
        _stage.StartNew();
        await _stage.ForgetAsync(() => { }).WaitAsync(Long);
        png.SetResult([1, 2, 3]);
        await Task.Delay(100);
        await _stage.SaveAsync(false).WaitAsync(Long);
        Assert.Empty(Files());
    }

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private static BoardText Heading(string text) => new(BoardTextKind.Heading, text);

    private static ScreenPicture Seen(Task<byte[]>? png = null) => new(
        new([], 10, 10), new(Screen.Bounds, 10, 10), Screen, new(new byte[1], 1, 1), [], png ?? Task.FromResult<byte[]>([1, 2, 3]));

    private static void Eventually(Func<bool> happens) => Assert.True(SpinWait.SpinUntil(happens, Long), "It did not happen within 5 s.");

    private BoardStage Stage(IPictureFinder? finder) =>
        new(_ui.Queue, _settings, _time, _ => _window) { Words = SomeWords.All, Keeper = _keeper, PictureFinder = finder };

    private BoardKeeper Keeper() => new(_folder, _time) { Words = SomeWords.All, Drawings = _root };

    private BoardState Empty() => new(Guid.NewGuid(), "", _time.GetUtcNow(), new(1536, 960), [], [], []);

    private Task Open() => _stage.OpenAsync(Screen, null, default).WaitAsync(Long);

    private void Do(Action<Blackboard> change) => _ui.Do(() => change(_stage.Current));

    /// <summary>Of an earlier run, a day after each other, the last one the newest.</summary>
    private async Task Keep(params string[] titles)
    {
        var earlier = Keeper();
        for (var i = 0; i < titles.Length; i++)
        {
            var board = new Blackboard(Empty());
            board.Add(default, Writer.Teacher, Heading(titles[i]));
            earlier.Keep(board.State);
        }

        await earlier.FlushAsync();
        for (var i = 0; i < titles.Length; i++)
        {
            File.SetLastWriteTimeUtc(FileOf(titles[i]), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(i));
        }
    }

    private async Task Keep(BoardState board)
    {
        var earlier = Keeper();
        earlier.Keep(board);
        await earlier.FlushAsync();
    }

    private async Task Choose(string title)
    {
        _window.List = null;
        _window.AskForList();
        Eventually(() => _window.List is not null);
        await Task.Yield();
        _window.Choose(_window.List!.Boards.Single(b => b.Title == title));
    }

    private string FileOf(string title) => Path.Combine(_folder, title + ".sarvboard");

    private string[] Files() => Directory.Exists(_folder) ? [.. Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)] : [];

    private BoardState Read(string title)
    {
        using var file = File.OpenRead(FileOf(title));
        return BoardFile.Read(file);
    }
}
