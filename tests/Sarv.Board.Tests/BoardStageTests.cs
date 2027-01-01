// The token given to WriteAsync finishes a block. It does not stop a test.
#pragma warning disable xUnit1051
using System.Diagnostics;
using Sarv.Board.Pictures;
using Sarv.Core.Ai;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;
using Sarv.Fakes;
using Sarv.Ink;

namespace Sarv.Board.Tests;

public sealed class BoardStageTests : IDisposable
{
    private static readonly MonitorInfo Screen = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1200), 1.25, true);
    private static readonly MonitorInfo Other = new(@"\\.\DISPLAY2", new(1920, 0, 1000, 800), 1, false);
    private static readonly BoardWords Words = SomeWords.All;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    private readonly ManualTime _time = new();
    private readonly FakeSettings _settings = new();
    private readonly OneThread _ui = new();
    private readonly StandInWindow _window = new();
    private readonly BoardStage _stage;
    private readonly Guid _answer = Guid.NewGuid();
    private readonly StandInPictures _pictures = new();
    private Exception? _noWindow;

    public BoardStageTests() =>
        _stage = new(_ui.Queue, _settings, _time, _ => _noWindow is { } fault ? throw fault : _window) { Words = Words, PictureFinder = _pictures };

    [Fact]
    public async Task Opening_ends_when_it_is_on_the_screen()
    {
        Assert.False(_stage.IsOpen);
        Assert.Null(_stage.Monitor);
        await Open();
        Assert.True(_stage.IsOpen);
        Assert.Equal(Screen, _stage.Monitor);
        Assert.True(_window.IsShown);
        Assert.NotEmpty(_window.Frames);
        Assert.Equal(new SizeD(1536, 960), _stage.Current.State.Page);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Asks_for_the_front_unless_a_check_leaves_it_out(bool asks)
    {
        using var stage = asks
            ? new BoardStage(_ui.Queue, _settings, _time, _ => _window) { Words = Words }
            : new BoardStage(_ui.Queue, _settings, _time, _ => _window) { Words = Words, AsksForFront = false };
        await stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        Assert.Equal(asks, _window.AsksForFront);
    }

    [Fact]
    public async Task Fades_in_and_settles_in_400_ms()
    {
        await Open();
        Assert.Equal((0, 0.985), (_window.Frames[0].Opacity, _window.Frames[0].Settling));
        Advance(0.2);
        Eventually(() => _window.Shown is { Opacity: > 0.5 and < 1, Settling: > 0.985 and < 1 });
        Advance(0.21);
        Eventually(() => _window.Shown is { Opacity: 1, Settling: 1, IsMoving: false });
    }

    [Fact]
    public async Task Without_motion_it_just_appears()
    {
        _window.HasMotion = false;
        await Open();
        Assert.Equal((1, 1), (_window.Frames[0].Opacity, _window.Frames[0].Settling));
    }

    [Fact]
    public async Task Nothing_is_drawn_while_nothing_changes()
    {
        await Open();
        await Write(Note("One"));
        Advance(2);
        Eventually(() => _window.Shown is { Opacity: 1, IsMoving: false } f && f.Blocks.All(b => b.IsSettled));
        await Task.Delay(50);
        var frames = _window.Frames.Count;
        Advance(10);
        await Task.Delay(100);
        Assert.Equal(frames, _window.Frames.Count);
    }

    [Fact]
    public async Task A_block_is_written_by_hand()
    {
        await Open();
        var writing = _stage.WriteAsync(_answer, Note("One"), default);
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null }]);
        Advance(0.5);
        Eventually(() => _window.Shown?.Blocks is [{ Since.TotalSeconds: > 0.4 }]);
        Assert.False(writing.IsCompleted);
        Advance(0.6);
        await writing.WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks is [{ Since: null }]);
        Assert.Equal([Note("One")], _stage.Sight.Blocks.Select(b => b.Content));
    }

    /// <summary>A finished block that is not known as one being written would flash up whole.</summary>
    [Fact]
    public async Task A_new_block_is_never_seen_whole_before_it_is_written()
    {
        await Open();
        for (var i = 0; i < 30; i++)
        {
            var from = _window.Frames.Count;
            using var cancel = new CancellationTokenSource();
            var writing = _stage.WriteAsync(_answer, Note($"{i}"), cancel.Token);
            Eventually(() => _window.Shown?.Blocks.Count == i + 1);
            Assert.All(_window.Frames.Skip(from).Where(f => f.Blocks.Count > i), f => Assert.NotNull(f.Blocks[i].Since));
            await cancel.CancelAsync();
            await writing.WaitAsync(Long);
        }
    }

    [Fact]
    public async Task Cancelling_finishes_the_block_at_once()
    {
        await Open();
        using var cancel = new CancellationTokenSource();
        var writing = _stage.WriteAsync(_answer, Note("One"), cancel.Token);
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null }]);
        var clock = Stopwatch.StartNew();
        await cancel.CancelAsync();
        await writing.WaitAsync(Long);
        Assert.InRange(clock.ElapsedMilliseconds, 0, 100);
        Eventually(() => _window.Shown?.Blocks is [{ Since: null }]);
        Assert.Single(_stage.Current.State.Blocks);
    }

    [Fact]
    public async Task What_was_cancelled_before_is_not_written()
    {
        await Open();
        await _stage.WriteAsync(_answer, Note("One"), new CancellationToken(true));
        Assert.Empty(_ui.Get(() => _stage.Current.State.Blocks));
    }

    [Fact]
    public async Task A_new_answer_finishes_the_block_of_the_old_one()
    {
        await Open();
        var old = _stage.WriteAsync(_answer, Note("Old"), default);
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null }]);
        var next = _stage.WriteAsync(Guid.NewGuid(), Note("New"), default);
        await old.WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks is [{ Since: null }, { Since: not null }]);
        Assert.False(next.IsCompleted);
    }

    [Fact]
    public async Task A_new_answer_is_followed_again()
    {
        await Open();
        for (var i = 0; i < 12; i++)
        {
            await Write(Note($"{i}"));
        }

        _stage.View.Pan(0, -3000);
        await Write(Note("The same answer"));
        Assert.Equal(3000, _stage.View.ToBoard(default).Y, 0.01);
        await _stage.WriteAsync(Guid.NewGuid(), Note("Another"), Soon());
        Eventually(() => Advanced(1) && _stage.View.ToBoard(default).Y == 960);
    }

    /// <summary>Otherwise the view would move a little with every block, and cut off what is at the top.</summary>
    [Fact]
    public async Task On_the_next_page_the_view_moves_once()
    {
        await Open();
        for (var i = 0; i < 12; i++)
        {
            await Write(Note($"{i}"));
        }

        Assert.Equal(new Pt(-120, 0), _stage.View.ToBoard(default));
        for (var i = 0; i < 12; i++)
        {
            await Write(Note($"{i}"));
            Eventually(() => Advanced(0.5) && _stage.View.ToBoard(default) == new Pt(-120, 960));
        }
    }

    [Fact]
    public async Task A_block_that_cannot_be_drawn_is_left_out()
    {
        await Open();
        await _stage.WriteAsync(_answer, Note(StandInWindow.Impossible), default).WaitAsync(Long);
        Assert.Empty(_stage.Sight.Blocks);
        await Write(Note("Two"));
        Eventually(() => _window.Shown?.Blocks is [{ Block.Content: BoardText { Text: "Two" } }]);
        Assert.Equal([Note("Two")], _stage.Sight.Blocks.Select(b => b.Content));

        // Nobody has to take back twice what they never saw.
        _ui.Do(() => _stage.Current.Undo());
        Assert.False(_ui.Get(_stage.Current.Undo));
    }

    [Fact]
    public async Task What_cannot_be_drawn_is_left_out_also_when_it_was_written_while_closed()
    {
        await _stage.WriteAsync(_answer, Note("One"), default).WaitAsync(Long);
        await _stage.WriteAsync(_answer, Note(StandInWindow.Impossible), default).WaitAsync(Long);
        await _stage.WriteAsync(_answer, Note("Three"), default).WaitAsync(Long);
        await Open();
        Eventually(() => _stage.Sight.Blocks.Count == 2);
        Assert.Equal([Note("One"), Note("Three")], _stage.Sight.Blocks.Select(b => b.Content));
        Eventually(() => _window.Shown?.Blocks is [{ Since: null }, { Since: null }]);
    }

    /// <summary>The names of blocks begin again on every board.</summary>
    [Fact]
    public async Task A_block_that_cannot_be_drawn_takes_none_from_a_new_board()
    {
        await Open();
        Task? next = null;
        _window.Refusing = () =>
        {
            _window.Refusing = null;
            _stage.StartNew();
            next = _stage.WriteAsync(_answer, Note("New"), default);
        };
        await _stage.WriteAsync(_answer, Note(StandInWindow.Impossible), default).WaitAsync(Long);
        Eventually(() => next is not null);
        Eventually(() => Advanced(0.3) && next!.IsCompleted);
        _ui.Do(() => { });
        Assert.Equal([Note("New")], _stage.Sight.Blocks.Select(b => b.Content));
    }

    [Fact]
    public async Task What_a_board_cannot_have_is_left_out()
    {
        await Open();
        ScriptCommand[] strange =
        [
            Note(""), new Circle(new(1, 1), 2, 2, null, null), new Change("b1", Note("x")), new Prefer("short"),
            new Generate(GenerateKind.Model3D, new("a", "b", "c", [], [])), new Feedback("q", true, "x"), new Say("x"), new OpenBoard(), new OfferBoard(),
        ];
        foreach (var command in strange)
        {
            await _stage.WriteAsync(_answer, command, default).WaitAsync(Long);
        }

        Assert.Empty(_ui.Get(() => _stage.Current.State.Blocks));
    }

    [Fact]
    public async Task The_writing_goes_on_while_a_picture_loads()
    {
        await Open();
        await Write(Cell);
        await Write(Note("Next"));
        Assert.Equal(("Plant cell", "A plant cell"), (_pictures[0].For, _pictures[0].Caption));
        Assert.Equal([Cell, Note("Next")], _stage.Sight.Blocks.Select(b => b.Content));
        Eventually(() => _window.Shown?.Blocks is [{ Since: null, Block.Picture: null }, { Since: null }]);
    }

    [Fact]
    public async Task A_found_picture_fades_in_within_300_ms()
    {
        await Open();
        await Write(Cell);
        Advance(1);
        _pictures[0].Answer.SetResult(Leaf);
        Eventually(() => _window.Shown?.Blocks is [{ Block.Picture: not null, Found: 0, IsSettled: false }]);
        Advance(0.1);
        Eventually(() => _window.Shown?.Blocks is [{ Found: > 0 and < 1 }]);
        Advance(0.19);
        Eventually(() => _window.Shown?.Blocks is [{ Found: > 0.9 and < 1 }]);
        Advance(0.02);
        Eventually(() => _window.Shown?.Blocks is [{ Found: 1, IsSettled: true }]);
        Assert.Equal(Leaf, _ui.Get(() => _stage.Current.State.Blocks[0].Picture));
    }

    [Fact]
    public async Task A_picture_found_while_its_caption_is_written_fades_in_too()
    {
        await Open();
        var writing = _stage.WriteAsync(_answer, Cell, default);
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null }]);
        Advance(0.5);
        _pictures[0].Answer.SetResult(Leaf);
        Eventually(() => _window.Shown?.Blocks is [{ Block.Picture: not null, Since.TotalSeconds: > 0.49 and < 0.51, Found: 0 }]);
        Assert.False(writing.IsCompleted);
        Advance(0.31);
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null, Found: 1 }]);
        Advance(0.3);
        await writing.WaitAsync(Long);
    }

    [Fact]
    public async Task Without_motion_a_found_picture_is_there_at_once()
    {
        _window.HasMotion = false;
        await Open();
        await Write(Cell);
        var from = _window.Frames.Count;
        _pictures[0].Answer.SetResult(Leaf);
        Eventually(() => _window.Shown?.Blocks is [{ Block.Picture: not null }]);
        Assert.All(_window.Frames.Skip(from), f => Assert.Equal(1, f.Blocks[0].Found));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_missing_picture_becomes_its_caption(bool isFault)
    {
        await Open();
        await Write(Cell);
        await Write(Note("Next"));
        var from = _window.Frames.Count;
        if (isFault)
        {
            _pictures[0].Answer.SetException(new InvalidOperationException("Something nobody thought of"));
        }
        else
        {
            _pictures[0].Answer.SetResult(null);
        }

        Eventually(() => _window.Shown?.Blocks is [{ Block.Content: BoardText }, _]);
        Assert.Equal([Note("A plant cell"), Note("Next")], _stage.Sight.Blocks.Select(b => b.Content));

        // It changes at once, and is neither gone nor written anew for a moment.
        Assert.All(_window.Frames.Skip(from), f => Assert.Equal((2, null, null), (f.Blocks.Count, f.Blocks[0].Since, f.Blocks[1].Since)));
        _stage.Undo();
        Eventually(() => _stage.Sight.Blocks.Count == 1);
        Assert.Equal(Note("A plant cell"), _stage.Sight.Blocks[0].Content);
    }

    /// <summary>The note needs less room, so what came after it goes back to the page before. An empty page would be left in sight.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_view_goes_along_when_a_missing_picture_makes_room(bool looksElsewhere)
    {
        await Open();
        for (var i = 1; i < 12; i++)
        {
            await Write(Note($"{i}"));
        }

        await Write(Cell);
        await Write(Note("On the next page"));
        Eventually(() => Advanced(0.5) && _stage.View.ToBoard(default) == new Pt(-120, 960));
        if (looksElsewhere)
        {
            _stage.View.Pan(0, -10);
        }

        _window.Heights["b12"] = 20;
        _pictures[0].Answer.SetResult(null);
        Eventually(() => _window.Shown?.Blocks is { Count: 13 } b && b[11].Block.Content is BoardText);
        Eventually(() => Advanced(0.5) && _window.Shown!.Blocks[12] is { At.Y: < 900, IsMoving: false });
        Assert.Equal(looksElsewhere ? 970 : 0, _stage.View.ToBoard(default).Y, 0.01);
    }

    [Fact]
    public async Task Switched_off_asks_nobody()
    {
        await Open();
        _settings.Save(_settings.Current with { Pictures = false });
        await Write(Cell);
        Assert.Equal(0, _pictures.Count);
        Assert.Equal([Note("A plant cell")], _stage.Sight.Blocks.Select(b => b.Content));
    }

    [Fact]
    public async Task Without_anybody_to_find_it_a_picture_is_a_note()
    {
        using var stage = new BoardStage(_ui.Queue, _settings, _time, _ => _window) { Words = Words };
        await stage.WriteAsync(_answer, Cell, default).WaitAsync(Long);
        Eventually(() => stage.Sight.Blocks.Select(b => b.Content).SequenceEqual([Note("A plant cell")]));
    }

    /// <summary>The student stopped the answer, but the block stays, and so does its wish.</summary>
    [Fact]
    public async Task Cancelling_the_answer_does_not_cancel_its_picture()
    {
        await Open();
        await _stage.WriteAsync(_answer, Cell, Soon());
        _pictures[0].Answer.SetResult(Leaf);
        Eventually(() => _window.Shown?.Blocks is [{ Block.Picture: not null }]);
    }

    [Fact]
    public async Task A_picture_found_while_the_board_is_closed_is_there_next_time()
    {
        await Open();
        await Write(Cell);
        _stage.Close();
        Eventually(() => Advanced(0.1) && !_window.IsShown);
        _pictures[0].Answer.SetResult(Leaf);
        Eventually(() => _ui.Get(() => _stage.Current.State.Blocks[0].Picture) is not null);
        var from = _window.Frames.Count;
        await Open();
        Assert.All(_window.Frames.Skip(from), f => Assert.Equal(1, f.Blocks[0].Found));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_picture_that_comes_after_undo_changes_nothing(bool isFound)
    {
        await Open();
        await Write(Cell);
        _stage.Undo();
        await Write(Note("Another"));
        _pictures[0].Answer.SetResult(isFound ? Leaf : null);
        await Task.Delay(50);
        Assert.Equal([Note("Another")], _stage.Sight.Blocks.Select(b => b.Content));
        Assert.Null(_ui.Get(() => _stage.Current.State.Blocks[0].Picture));
    }

    /// <summary>The names of blocks begin again there, and the same may be searched for.</summary>
    [Fact]
    public async Task A_picture_for_an_old_board_never_lands_on_a_new_one()
    {
        await Open();
        await Write(Cell);
        Assert.False(_pictures[0].Token.IsCancellationRequested);
        _stage.StartNew();
        await Write(Cell);
        Assert.True(_pictures[0].Token.IsCancellationRequested);
        Assert.False(_pictures[1].Token.IsCancellationRequested);
        _pictures[0].Answer.SetResult(Leaf);
        await Task.Delay(50);
        Assert.Null(_ui.Get(() => _stage.Current.State.Blocks[0].Picture));
        _pictures[1].Answer.SetResult(Leaf);
        Eventually(() => _ui.Get(() => _stage.Current.State.Blocks[0].Picture) is not null);
    }

    [Fact]
    public async Task Nothing_is_looked_for_any_more_when_it_is_disposed()
    {
        await Open();
        await Write(Cell);
        Assert.False(_pictures[0].Token.IsCancellationRequested);
        _stage.Dispose();
        Assert.True(_pictures[0].Token.IsCancellationRequested);
        _pictures[0].Answer.SetResult(Leaf);
    }

    [Fact]
    public async Task Writing_waits_until_the_board_is_open()
    {
        var ready = new TaskCompletionSource();
        _window.Ready = ready.Task;
        var opening = _stage.OpenAsync(Screen, null, default);
        var writing = _stage.WriteAsync(_answer, Note("One"), default);
        Advance(5);
        await Task.Delay(50);
        Assert.False(writing.IsCompleted);
        ready.SetResult();
        await opening.WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks is [{ Since: { } since }] && since < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task On_a_closed_board_it_is_written_at_once()
    {
        await _stage.WriteAsync(_answer, Note("One"), default).WaitAsync(Long);
        await Open();
        Eventually(() => _window.Shown?.Blocks is [{ Since: null }]);
    }

    [Fact]
    public async Task Closing_finishes_the_writing_and_fades_out()
    {
        await Open();
        Advance(1);
        Eventually(() => _window.Shown is { Opacity: 1 });
        var writing = _stage.WriteAsync(_answer, Note("One"), default);
        Eventually(() => _window.Shown?.Blocks.Count == 1);
        _stage.Close();
        Assert.False(_stage.IsOpen);
        Assert.Null(_stage.Monitor);
        await writing.WaitAsync(Long);
        Eventually(() => Advanced(0.02) && _window.Shown is { Opacity: > 0 and < 1 });
        Assert.True(_window.IsShown);
        Eventually(() => Advanced(0.1) && !_window.IsShown);
        Assert.Single(_stage.Current.State.Blocks);
    }

    [Fact]
    public async Task The_button_closes_it()
    {
        await Open();
        _ui.Do(_window.AskToClose);
        Eventually(() => Advanced(0.1) && !_window.IsShown);
        Assert.False(_stage.IsOpen);
    }

    [Fact]
    public async Task Opened_again_it_is_the_same_board()
    {
        await Open();
        await Write(Note("One"));
        var id = _stage.Sight.Id;
        _stage.Close();
        await Open();
        Assert.Equal(id, _stage.Sight.Id);
        Assert.True(_window.IsShown);
        Eventually(() => Advanced(0.5) && _window.Shown is { Opacity: 1, Blocks.Count: 1 });
        await Task.Delay(50);
        Assert.True(_window.IsShown);
    }

    [Fact]
    public async Task Without_graphics_opening_fails_and_nothing_stays_on_the_screen()
    {
        _window.Fail = new InvalidOperationException("No graphics");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long));
        Assert.False(_stage.IsOpen);
        Assert.False(_stage.CanKeepScreen);
        Eventually(() => !_window.IsShown);

        // And it can be tried again.
        _window.Fail = null;
        await Open();
        Assert.True(_window.IsShown);
    }

    [Fact]
    public async Task Without_a_window_opening_fails()
    {
        _noWindow = new InvalidOperationException("No window");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _stage.OpenAsync(Screen, null, default).WaitAsync(Long));
        Assert.False(_stage.IsOpen);
        _noWindow = null;
        await Open();
    }

    [Fact]
    public async Task Opening_can_be_cancelled()
    {
        _window.Ready = new TaskCompletionSource().Task;
        using var cancel = new CancellationTokenSource();
        var opening = _stage.OpenAsync(Screen, null, cancel.Token);
        Eventually(() => _window.IsShown);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening.WaitAsync(Long));
        Assert.False(_stage.IsOpen);
        Eventually(() => !_window.IsShown);
    }

    [Fact]
    public async Task Cancelling_an_older_opening_leaves_the_newer_one()
    {
        var ready = new TaskCompletionSource();
        _window.Ready = ready.Task;
        using var cancel = new CancellationTokenSource();
        var older = _stage.OpenAsync(Screen, null, cancel.Token);
        var newer = _stage.OpenAsync(Other, Seen(), default);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => older.WaitAsync(Long));
        Assert.True(_stage.CanKeepScreen);
        ready.SetResult();
        await newer.WaitAsync(Long);
        Assert.True(_stage.IsOpen);
        Assert.True(_window.IsShown);
        Assert.Equal(Other, _stage.Monitor);
    }

    [Fact]
    public async Task Cancelling_the_newest_opening_ends_the_older_ones_too()
    {
        using var cancel = new CancellationTokenSource();
        var ready = new TaskCompletionSource();
        _window.Ready = ready.Task;
        var older = _stage.OpenAsync(Screen, null, default);
        var newer = _stage.OpenAsync(Screen, Seen(), cancel.Token);
        Eventually(() => _window.IsShown);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => newer.WaitAsync(Long));
        ready.SetResult();
        await older.WaitAsync(Long);
        Assert.False(_stage.IsOpen);
        Assert.False(_stage.CanKeepScreen);
        Eventually(() => !_window.IsShown);
    }

    [Fact]
    public async Task An_open_board_that_cannot_be_shown_again_is_closed()
    {
        await Open();
        _window.FailToShow = new InvalidOperationException("No place");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _stage.OpenAsync(Other, Seen(), default).WaitAsync(Long));
        Assert.False(_stage.IsOpen);
        Assert.False(_stage.CanKeepScreen);
        Eventually(() => !_window.IsShown);
        await _stage.WriteAsync(_answer, Note("One"), default).WaitAsync(Long);

        _window.FailToShow = null;
        await Open();
        Eventually(() => _window.Shown?.Blocks.Count == 1);
    }

    [Fact]
    public async Task An_open_board_stays_when_opening_it_again_is_cancelled()
    {
        await Open();
        var ready = new TaskCompletionSource();
        _window.Ready = ready.Task;
        using var cancel = new CancellationTokenSource();
        var again = _stage.OpenAsync(Other, null, cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => again.WaitAsync(Long));
        ready.SetResult();
        Assert.True(_stage.IsOpen);
        await Write(Note("One"));
        Assert.Equal(Other, _window.Shown!.Look.Monitor);
    }

    /// <summary>A frame for the old place can still be on its way when the board is opened at another one.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_frame_from_before_does_not_end_a_new_opening(bool fails, bool isLate)
    {
        await Open();
        using var started = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        _window.Rendering = () =>
        {
            started.Set();
            go.Wait(Long);
            _window.Rendering = null;
            if (fails)
            {
                throw new InvalidOperationException("Gone for a moment");
            }
        };
        _ui.Do(() => _stage.Current.Add(_answer, Writer.Teacher, Note("One")));
        Assert.True(started.Wait(Long));
        var ready = new TaskCompletionSource();
        _window.Ready = ready.Task;
        var again = _stage.OpenAsync(Other, null, default);
        if (isLate)
        {
            // The window is at its new place before the old frame ends.
            ready.SetResult();
            for (var i = 0; i < 5; i++)
            {
                _ui.Do(() => { });
            }
        }

        go.Set();
        await Task.Delay(50);
        ready.TrySetResult();
        await again.WaitAsync(Long);
        Assert.Equal(Other, _window.Shown!.Look.Monitor);
        await Write(Note("Two"));
    }

    /// <summary>Otherwise the next opening would begin with the old picture.</summary>
    [Fact]
    public async Task Hiding_waits_for_the_frame_that_is_being_drawn()
    {
        await Open();
        Eventually(() => Advanced(0.5) && _window.Opacity == 1);
        await Task.Delay(50);
        using var started = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        _window.Rendering = () =>
        {
            started.Set();
            go.Wait(Long);
        };
        _ui.Do(() => _stage.Current.Add(_answer, Writer.Teacher, Note("One")));
        Assert.True(started.Wait(Long));
        _ui.Do(() =>
        {
            _ = _stage.OpenAsync(Screen, null, default);
            _stage.Close();
        });

        // Whatever wants to hide it now has had its turn before the frame ends.
        for (var i = 0; i < 5; i++)
        {
            _ui.Do(() => { });
        }

        _window.Rendering = null;
        go.Set();
        await Task.Delay(100);
        Assert.False(_window.IsShown);
        Assert.Equal(0, _window.Opacity);
    }

    [Fact]
    public async Task Closed_while_it_opens_it_does_not_appear()
    {
        var ready = new TaskCompletionSource();
        _window.Ready = ready.Task;
        var opening = _stage.OpenAsync(Screen, Seen(), default);
        Eventually(() => _window.IsShown);
        _stage.Close();
        ready.SetResult();
        await opening.WaitAsync(Long);
        Eventually(() => !_window.IsShown);
        Assert.False(_stage.IsOpen);
        Assert.Empty(_window.Frames);
        await Open();
        Assert.True(_window.IsShown);
    }

    [Fact]
    public async Task A_fault_while_drawing_costs_no_block()
    {
        await Open();
        _window.Fail = new InvalidOperationException("Gone for a moment");
        await _stage.WriteAsync(_answer, Note("One"), default).WaitAsync(Long);
        Assert.True(_stage.IsOpen);
        _window.Fail = null;
        Eventually(() => Advanced(0.5) && _window.Shown?.Blocks is [{ Since: null }]);
    }

    [Fact]
    public async Task After_a_reset_the_same_is_drawn_again()
    {
        await Open();
        await Write(Note("One"));
        Advance(1);
        Eventually(() => _window.Shown is { Opacity: 1, IsMoving: false, Blocks: [{ Since: null }] });
        await Task.Delay(50);
        var frames = _window.Frames.Count;
        _window.Lose();
        Eventually(() => _window.Frames.Count > frames);
        Assert.Equal(1, _window.Resets);
        Assert.True(_window.Shown!.Shows(_window.Frames[frames - 1]));
    }

    [Fact]
    public async Task On_another_monitor_the_board_stays_and_fits()
    {
        await Open();
        await Write(Note("One"));
        _ui.Do(() => _window.MoveTo(Other));
        Eventually(() => _window.Shown?.Look.Monitor == Other);
        Assert.Equal(Other, _stage.Monitor);
        Assert.Equal(new SizeD(1536, 960), _stage.Current.State.Page);
        Assert.Equal(1000 / 1536.0, _window.Shown!.Camera.Zoom, 0.001);
        Assert.Single(_window.Shown.Blocks);
    }

    [Fact]
    public async Task The_light_board_comes_at_once()
    {
        await Open();
        Assert.Equal(Chalk.Dark, _window.Shown!.Look.Chalk);
        _settings.Save(_settings.Current with { LightBoard = true });
        Eventually(() => _window.Shown?.Look.Chalk == Chalk.Light);
        Eventually(() => _window.Chalk == Chalk.Light);
    }

    [Fact]
    public async Task Blocks_below_a_picture_move_up_when_it_makes_its_block_lower()
    {
        await Open();
        var wanted = new Picture("Cell", "A cell");
        _ui.Do(() =>
        {
            _stage.Current.Add(_answer, Writer.Teacher, wanted);
            _stage.Current.Add(_answer, Writer.Teacher, Note("Below"));
        });
        Advance(1);
        Eventually(() => _window.Shown is { Opacity: 1, Blocks: [_, { At.Y: 64 + 100 + 24 }] });
        _ui.Do(() => _stage.Current.SetPicture("b1", wanted, new([1], 10, 4, "", null)));
        Eventually(() => _window.Shown?.Blocks is [_, { IsMoving: true }]);
        Advance(0.05);
        Eventually(() => _window.Shown?.Blocks is [_, { At.Y: > 64 + 40 + 24 and < 64 + 100 + 24 }]);
        Advance(0.16);
        Eventually(() => _window.Shown?.Blocks is [_, { At.Y: 64 + 40 + 24, IsMoving: false }]);
    }

    [Fact]
    public async Task A_block_that_the_student_moves_goes_with_the_hand()
    {
        await Open();
        await Write(Note("One"));
        _ui.Do(() => _stage.Current.Pin("b1", new(700, 300)));
        Eventually(() => _window.Shown?.Blocks is [{ At: { X: 700, Y: 300 }, IsMoving: false }]);
        Assert.Equal("b1", _stage.View.BlockAt(new(710, 310)));
    }

    /// <summary>The AI is asked while the board opens. It must not think later that this is another board.</summary>
    [Fact]
    public async Task An_empty_board_stays_the_same_on_a_monitor_of_another_size()
    {
        var id = _stage.Sight.Id;
        await _stage.OpenAsync(Other, null, default).WaitAsync(Long);
        Assert.Equal(new SizeD(1000, 800), _stage.Current.State.Page);
        Assert.Equal(id, _stage.Sight.Id);
    }

    /// <summary>The app leaves all its windows out of pictures of the screen, but not this one.</summary>
    [Fact]
    public async Task The_window_is_told_of_before_it_is_shown()
    {
        (nint Window, bool IsShown)? made = null;
        using var stage = new BoardStage(_ui.Queue, _settings, _time, _ => _window) { Words = Words, WindowMade = w => made = (w, _window.IsShown) };
        Assert.Null(made);
        await stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        Assert.Equal((42, false), made);
    }

    [Fact]
    public async Task Escape_is_for_an_open_board_that_has_the_student()
    {
        Assert.False(_stage.OwnsEscape);
        await Open();
        Assert.True(_stage.OwnsEscape);
        _window.OwnsEscape = false;
        Assert.False(_stage.OwnsEscape);
    }

    /// <summary>The student may type in another window by now, and would not see what they type.</summary>
    [Fact]
    public async Task Writing_never_brings_the_board_above_another_window()
    {
        await Open();
        await _stage.WriteAsync(Guid.NewGuid(), Note("One"), Soon());
        await _stage.WriteAsync(Guid.NewGuid(), Note("Two"), Soon());
        Assert.Equal(0, _ui.Get(() => _window.TimesInFront));
        _stage.ComeToFront();
        Assert.Equal(1, _ui.Get(() => _window.TimesInFront));

        // A closed one is not opened by that.
        _stage.Close();
        _stage.ComeToFront();
        Assert.Equal(1, _ui.Get(() => _window.TimesInFront));
    }

    [Theory]
    [InlineData(0, 0, 1920, 1200, false, true)] // behind the board, because Windows did not give it the front
    [InlineData(-8, -8, 1936, 1216, false, true)] // the same, maximised
    [InlineData(700, 12, 500, 50, true, false)] // above it
    [InlineData(2000, 100, 800, 600, false, false)] // on the other monitor
    [InlineData(1500, 100, 800, 600, false, false)] // half of it
    public void A_window_that_is_in_sight_keeps_Escape(double x, double y, double width, double height, bool isAbove, bool isHidden) =>
        Assert.Equal(isHidden, BlackboardWindow.Hides(Screen.Bounds, new(x, y, width, height), isAbove));

    [Fact]
    public async Task Undo_and_talk_reach_the_board()
    {
        await Open();
        await Write(Note("One"));
        _stage.AddTalk(new(true, "Why?"));
        _stage.Undo();
        Eventually(() => _stage.Sight is { Blocks.Count: 0, Talk: [{ Text: "Why?" }] });
        Eventually(() => _window.Shown?.Blocks.Count == 0);
    }

    [Fact]
    public async Task Undo_while_writing_ends_the_writing()
    {
        await Open();
        var writing = _stage.WriteAsync(_answer, Note("One"), default);
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null }]);
        _stage.Undo();
        await writing.WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks.Count == 0);
    }

    [Fact]
    public async Task A_new_board_takes_the_place_of_the_old_one()
    {
        await Open();
        await Write(Note("One"));
        _stage.View.Pan(0, -500);
        var old = _stage.Sight.Id;
        var writing = _stage.WriteAsync(_answer, Note("Two"), default);
        Eventually(() => _window.Shown?.Blocks.Count == 2);
        _stage.StartNew();
        await writing.WaitAsync(Long);
        Eventually(() => _window.Shown is { Blocks.Count: 0, Camera: { X: -120, Y: 0, Zoom: 1 } });
        Assert.NotEqual(old, _stage.Sight.Id);
        Assert.Empty(_stage.Sight.Blocks);
        await Write(Note("Three"));
        Assert.Single(_stage.Sight.Blocks);
    }

    private async Task Gone()
    {
        for (var i = 0; i < 500 && _window.IsShown; i++)
        {
            Advance(0.05);
            await Task.Delay(2);
        }

        Assert.False(_window.IsShown);
    }

    [Fact]
    public async Task The_screen_is_kept_only_when_asked()
    {
        Assert.False(_stage.CanKeepScreen);
        await _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long);
        Assert.True(_stage.CanKeepScreen);
        Assert.Empty(_stage.Current.State.Blocks);
        _stage.KeepScreen();
        Assert.False(_stage.CanKeepScreen);
        Eventually(() => _window.Shown?.Blocks is [{ Block: { Content: Picture { Caption: "Your screen" }, Picture: { Width: 1920, Height: 1200, Png: [1, 2, 3] } } }]);
        _stage.KeepScreen();
        await Task.Delay(50);
        Assert.Single(_ui.Get(() => _stage.Current.State.Blocks));
    }

    /// <summary>The board covers what the student came from, and that is what the first question is about.</summary>
    [Fact]
    public async Task An_empty_board_gives_the_page_it_was_opened_from()
    {
        var page = Seen();
        Assert.Null(_stage.OpenedFrom);
        await _stage.OpenAsync(Screen, page, default).WaitAsync(Long);
        Assert.Same(page, _stage.OpenedFrom);
        _window.IsUnderOthers = true;
        Assert.Null(_stage.OpenedFrom);
        _window.IsUnderOthers = false;

        // A question that got no answer changes nothing.
        _stage.AddTalk(new(true, "What is this?"));
        Assert.Same(page, _ui.Get(() => _stage.OpenedFrom));
        _stage.AddTalk(new(false, "A cell."));
        Assert.Null(_ui.Get(() => _stage.OpenedFrom));
    }

    [Fact]
    public async Task A_board_with_anything_on_it_gives_no_page()
    {
        await _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long);
        _ui.Get(() =>
        {
            _stage.Current.AddStroke(new([new(1, 1), new(9, 9)], "#FFFFFF", 2), null);
            return true;
        });
        Assert.Null(_stage.OpenedFrom);
        _stage.Undo();
        Assert.NotNull(_ui.Get(() => _stage.OpenedFrom));
        await Write(Note("One"));
        Assert.Null(_stage.OpenedFrom);
        _stage.Close();
        Assert.Null(_stage.OpenedFrom);
    }

    [Fact]
    public async Task The_screen_is_forgotten_with_the_board()
    {
        await _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long);
        _stage.Close();
        Assert.False(_stage.CanKeepScreen);
        await _stage.OpenAsync(Screen, Seen(), default).WaitAsync(Long);
        _stage.StartNew();
        Assert.False(_stage.CanKeepScreen);
        _stage.KeepScreen();
        await Task.Delay(50);
        Assert.Empty(_ui.Get(() => _stage.Current.State.Blocks));
    }

    [Fact]
    public async Task Two_minutes_after_closing_the_graphics_card_is_free()
    {
        await Open();
        await Write(Note("One"));
        _stage.Close();
        await Gone();
        Advance(119);
        await Task.Delay(50);
        Assert.Equal(0, _window.LetGoes);
        Advance(2);
        Eventually(() => _window.LetGoes == 1);

        // Once is enough.
        Advance(500);
        await Task.Delay(50);
        Assert.Equal(1, _window.LetGoes);

        // Everything is there again, and goes again.
        var frames = _window.Frames.Count;
        await Open();
        Assert.True(_window.Frames.Count > frames);
        Assert.Single(_window.Shown!.Blocks);
        _stage.Close();
        await Gone();
        Advance(121);
        Eventually(() => _window.LetGoes == 2);
    }

    [Fact]
    public async Task A_board_that_was_opened_again_keeps_its_graphics()
    {
        await Open();
        _stage.Close();
        await Gone();
        Advance(100);
        await Open();
        Advance(300);
        await Task.Delay(50);
        Assert.Equal(0, _window.LetGoes);

        // It counts from the last time it was closed.
        _stage.Close();
        await Gone();
        Advance(100);
        await Task.Delay(50);
        Assert.Equal(0, _window.LetGoes);
    }

    [Fact]
    public async Task Getting_ready_shows_nothing()
    {
        // Whatever is wrong is said when somebody wants the board.
        _noWindow = new InvalidOperationException("No window");
        await _stage.GetReadyAsync().WaitAsync(Long);
        Assert.Empty(_window.Asked);

        _noWindow = null;
        await _stage.GetReadyAsync().WaitAsync(Long);
        Assert.Equal(["ready"], _window.Asked);
        Assert.False(_window.IsShown);
        Assert.False(_stage.IsOpen);
        Assert.Empty(_window.Frames);
    }

    [Fact]
    public async Task Tells_what_changed()
    {
        var told = 0;
        _stage.Changed += () => Interlocked.Increment(ref told);
        await Open();
        Assert.True(told > 0);
        var before = told;
        await Write(Note("One"));
        Assert.True(told > before);
        before = told;
        _stage.Close();
        Assert.True(told > before);
    }

    [Fact]
    public async Task Disposing_ends_everything()
    {
        await Open();
        var writing = _stage.WriteAsync(_answer, Note("One"), default);
        _stage.Dispose();
        await writing.WaitAsync(Long);
        Eventually(() => _window.IsDisposed);
        await _stage.WriteAsync(_answer, Note("Two"), default).WaitAsync(Long);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => _stage.OpenAsync(Screen, null, default));
    }

    public void Dispose()
    {
        _stage.Dispose();
        _ui.Dispose();
    }

    private static Picture Cell { get; } = new("Plant cell", "A plant cell");

    private static PictureData Leaf { get; } = new([1], 10, 4, "Name, CC0", null);

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private static ScreenPicture Seen() => new(
        new([], 10, 10), new(Screen.Bounds, 10, 10), Screen, new(new byte[1], 1, 1), [], Task.FromResult<byte[]>([1, 2, 3]));

    private static CancellationToken Soon() => new CancellationTokenSource(200).Token;

    private Task Open() => _stage.OpenAsync(Screen, null, default).WaitAsync(Long);

    /// <summary>To its end.</summary>
    private async Task Write(ScriptCommand command)
    {
        var writing = _stage.WriteAsync(_answer, command, default);
        Eventually(() => Advanced(0.3) && writing.IsCompleted);
        await writing;
    }

    private void Advance(double seconds) => _time.Advance(TimeSpan.FromSeconds(seconds));

    private bool Advanced(double seconds)
    {
        Advance(seconds);
        return true;
    }

    private static void Eventually(Func<bool> happens)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < Long; Thread.Sleep(2))
        {
            if (happens())
            {
                return;
            }
        }

        Assert.Fail("It did not happen within 5 s.");
    }
}

/// <summary>Finds what the test says, when the test says it.</summary>
internal sealed class StandInPictures : IPictureFinder
{
    private readonly List<Search> _searches = [];

    public int Count
    {
        get
        {
            lock (_searches)
            {
                return _searches.Count;
            }
        }
    }

    /// <summary>Waits until somebody has asked so often.</summary>
    public Search this[int index]
    {
        get
        {
            Assert.True(SpinWait.SpinUntil(() => Count > index, TimeSpan.FromSeconds(5)));
            lock (_searches)
            {
                return _searches[index];
            }
        }
    }

    public Task<PictureData?> FindAsync(string search, string caption, CancellationToken ct)
    {
        var asked = new Search(search, caption, ct, new());
        lock (_searches)
        {
            _searches.Add(asked);
        }

        return asked.Answer.Task;
    }

    public sealed record Search(string For, string Caption, CancellationToken Token, TaskCompletionSource<PictureData?> Answer);
}
