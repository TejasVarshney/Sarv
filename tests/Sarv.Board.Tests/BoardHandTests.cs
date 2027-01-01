// The token given to WriteAsync finishes a block. It does not stop a test.
#pragma warning disable xUnit1051
using System.Diagnostics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Fakes;
using Windows.System;

namespace Sarv.Board.Tests;

/// <summary>The student's hand on the board of the app, while the teacher writes there too.</summary>
public sealed class BoardHandTests : IDisposable
{
    private static readonly MonitorInfo Screen = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1200), 1.25, true);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);
    private static readonly Pt Empty = new(1000, 700);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Sarv.Board.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTime _time = new();
    private readonly OneThread _ui = new();
    private readonly StandInWindow _window = new() { HasMotion = false };
    private readonly BoardKeeper _keeper;
    private readonly BoardStage _stage;
    private readonly Guid _answer = Guid.NewGuid();

    public BoardHandTests()
    {
        _keeper = new(_folder, _time) { Words = SomeWords.All };
        _stage = new(_ui.Queue, new FakeSettings(), _time, _ => _window) { Words = SomeWords.All, Keeper = _keeper };
    }

    public void Dispose()
    {
        _stage.Dispose();
        _ui.Dispose();
        _keeper.FlushAsync().Wait(Long);
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task What_the_student_writes_is_their_own_for_the_AI()
    {
        await Open("one");
        Type(On("b1"), "two");
        _ui.Do(() => _window.Tools.KeepText());
        Type(Empty, "mine");
        _ui.Do(() => _window.Tools.KeepText());
        Assert.Equal([("b1", Writer.Student, Note("two")), ("b2", Writer.Student, Note("mine"))], _stage.Sight.Blocks.Select(b => (b.Id, b.By, (BoardText)b.Content)));
        Eventually(() => _window.Shown?.Blocks is [{ IsOpen: false, Since: null }, { IsOpen: false, Since: null }]);
    }

    [Fact]
    public async Task A_block_goes_with_the_hand_and_the_layout_leaves_it_alone()
    {
        await Open("one", "two");
        var steps = Steps(() => _ui.Do(() =>
        {
            _window.Tools.Down(On("b2"));
            _window.Tools.Move(Empty);
        }));
        Assert.Equal(0, steps);
        var at = _ui.Get(() => _window.Tools.Hand.Moving!.Value.At);
        Eventually(() => _window.Shown?.Blocks is [_, { IsMoving: true } moving] && moving.At == at);
        Assert.Equal("b2", _window.Shown!.Chosen);

        // What stood above it becomes lower, and more is written.
        _window.Heights["b1"] = 300;
        _ui.Do(() => _stage.Current.Replace("b1", Note("longer")));
        _ = _stage.WriteAsync(_answer, Note("three"), default);
        Eventually(() => _window.Shown?.Blocks is [_, _, { At.Y: > 400 }]);
        Assert.Equal(at, _window.Shown!.Blocks[1].At);

        _ui.Do(() => _window.Tools.Up(Empty));
        Eventually(() => _window.Shown?.Blocks is [_, { IsMoving: false } dropped, _] && dropped.At == at);
        Assert.Equal(at, _ui.Get(() => _stage.Current.State.Blocks[1].PinnedAt));

        // Never was it seen anywhere else after that.
        var first = _window.Frames.ToList().FindIndex(f => f.Blocks.Count > 1 && f.Blocks[1].IsMoving);
        Assert.All(_window.Frames.Skip(first), f => Assert.Equal(at, f.Blocks[1].At));
    }

    [Fact]
    public async Task A_moved_block_goes_back_where_it_was_after_undo()
    {
        await Open("one");
        _ui.Do(() =>
        {
            _window.Tools.Down(On("b1"));
            _window.Tools.Up(Empty);
        });
        _stage.Undo();
        Eventually(() => _window.Shown?.Blocks is [{ At: { X: 64, Y: 64 } }]);
    }

    [Fact]
    public async Task An_open_text_box_keeps_its_place_while_the_teacher_writes()
    {
        await Open("one", "two");
        Type(On("b2"), "my own w");
        Eventually(() => _window.Shown?.Blocks is [{ IsOpen: false }, { IsOpen: true }]);
        var (camera, text) = (_stage.View.Camera, _ui.Get(() => _window.Tools.Text!));
        _window.Heights["b1"] = 300;
        _ui.Do(() => _stage.Current.Replace("b1", Note("longer")));
        for (var i = 0; i < 16; i++)
        {
            await _stage.WriteAsync(Guid.NewGuid(), Note($"{i}"), Soon());
        }

        Eventually(() => _window.Shown?.Blocks.Count == 18);
        Assert.Equal(("my own w", camera), (text.Typed, _stage.View.Camera));
        Assert.Equal(188, _window.Shown!.Blocks[1].At.Y);

        // After that it goes where the layout has it.
        _ui.Do(() => _window.Tools.KeepText());
        Eventually(() => _window.Shown?.Blocks[1] is { At.Y: 388, IsOpen: false });
    }

    [Fact]
    public async Task A_block_that_is_still_being_written_is_whole_once_the_student_types_in_it()
    {
        await Open();
        var writing = _stage.WriteAsync(_answer, Note("one"), default);
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null }]);
        Type(On("b1"), "two");
        await writing.WaitAsync(Long);
        _ui.Do(() => _window.Tools.KeepText());
        Eventually(() => _window.Shown?.Blocks is [{ Since: null, IsOpen: false, Block.Content: BoardText { Text: "two" } }]);
    }

    [Fact]
    public async Task The_trail_of_the_pen_is_seen_at_once_and_is_one_change()
    {
        await Open("one");
        await _keeper.FlushAsync();
        var (inks, changes) = (_window.Inks, 0);
        _ui.Do(() =>
        {
            _stage.Current.Changed += () => changes++;
            _window.Tools.Tool = BoardTool.Pen;
            _window.Tools.Down(On("b1"));
        });
        for (var i = 1; i <= 50; i++)
        {
            _ui.Do(() => _window.Tools.Move(new(On("b1").X + (i * 5), On("b1").Y)));
        }

        Eventually(() => _window.Shown?.Trail is { Count: 51, At: { X: 64, Y: 64 } });
        Assert.Equal(0, changes);
        _ui.Do(() => _window.Tools.Up(new(On("b1").X + 250, On("b1").Y)));
        Eventually(() => _window.Shown is { Trail: null, Blocks: [{ Block.Strokes.Count: 1 }] });
        Assert.Equal(1, changes);

        // Without one frame in which it is missing, or is there twice.
        var drawn = _window.Frames.SkipWhile(f => f.Trail is null);
        Assert.All(drawn, f => Assert.NotEqual(f.Trail is null, f.Blocks[0].Block.Strokes.Count == 0));

        // To write a block anew for a stroke on it would take longer than a frame.
        Assert.Equal(inks, _window.Inks);
        _stage.Undo();
        Eventually(() => _window.Shown?.Blocks is [{ Block.Strokes.Count: 0 }]);
        Assert.Equal(inks, _window.Inks);
    }

    /// <summary>
    /// The drawing thread may look at any moment. A slow listener gives it time to do so between the end of what the hand
    /// does and the change of the board.
    /// </summary>
    [Theory]
    [InlineData("move")]
    [InlineData("stroke")]
    [InlineData("text")]
    public async Task What_the_hand_has_done_is_never_gone_for_a_moment(string what)
    {
        await Open("one");
        _ui.Do(() => _window.Tools.Changed += () => Thread.Sleep(20));
        var on = On("b1");
        for (var i = 0; i < 5; i++)
        {
            var (at, strokes) = (new Pt(on.X + 100 + (i * 50), on.Y), i);
            var corner = _stage.View.ToBoard(at).X - 10;
            switch (what)
            {
                case "move":
                    _ui.Do(() =>
                    {
                        _window.Tools.Down(On("b1"));
                        _window.Tools.Move(at);
                    });
                    Eventually(() => _window.Shown!.Blocks[0] is { IsMoving: true } moving && Math.Abs(moving.At.X - corner) < 0.01);
                    break;
                case "stroke":
                    _ui.Do(() =>
                    {
                        _window.Tools.Tool = BoardTool.Pen;
                        _window.Tools.Down(on);
                        _window.Tools.Move(at);
                    });
                    Eventually(() => _window.Shown!.Trail is { Count: 2 });
                    break;
                default:
                    Type(on, $"two {i}");
                    Eventually(() => _window.Shown!.Blocks[0].IsOpen);
                    break;
            }

            var from = _window.Frames.Count;
            _ui.Do(() =>
            {
                _window.Tools.Up(at);
                _window.Tools.KeepText();
            });
            Eventually(() => _window.Frames.Count > from && _window.Shown is { Trail: null, Blocks: [{ IsMoving: false, IsOpen: false }] });
            Assert.All(_window.Frames.Skip(from), frame =>
            {
                var block = frame.Blocks[0];
                Assert.True(what switch
                {
                    "move" => Math.Abs(block.At.X - corner) < 0.01,
                    "stroke" => block.Block.Strokes.Count == strokes + (frame.Trail is null ? 1 : 0),
                    _ => block.IsOpen || block.Block.Content is BoardText { Text: var text } && text == $"two {strokes}",
                });
            });
        }
    }

    /// <summary>The block is gone, and with it the place that the stroke is drawn from.</summary>
    [Fact]
    public async Task A_stroke_stays_in_its_place_when_its_block_is_undone_by_voice()
    {
        await Open("one");
        _ui.Do(() =>
        {
            _window.Tools.Tool = BoardTool.Pen;
            _window.Tools.Down(On("b1"));
            _window.Tools.Move(Empty);
        });
        Eventually(() => _window.Shown?.Trail is { At: { X: 64, Y: 64 } });
        _stage.Undo();
        Eventually(() => _window.Shown?.Blocks.Count == 0);
        Assert.Equal(new Pt(64, 64), _window.Shown!.Trail?.At);
    }

    [Fact]
    public async Task Undo_by_voice_also_brings_back_the_words_that_Escape_threw_away()
    {
        await Open("one");
        Type(On("b1"), "two");
        Assert.True(_stage.Escape());
        _stage.Undo();
        Assert.Equal("two", _ui.Get(() => _window.Tools.Text?.Typed));

        // And Esc leaves that one too.
        Eventually(() => _window.Shown!.Blocks is [{ IsOpen: true }]);
        Assert.True(_stage.Escape());
        Assert.Null(_ui.Get(() => _window.Tools.Text));
    }

    [Fact]
    public async Task A_picture_that_comes_late_to_the_board_before_does_not_disturb_this_one()
    {
        await Open("one");
        var left = _stage.Current;
        _stage.StartNew();
        Eventually(() => _stage.Current != left);
        Type(Empty, "mine");
        _ui.Do(() => left.Add(default, Writer.Student, Note("late")));
        _ui.Do(() => _stage.View.FollowAgain());
        _ui.Do(() => _stage.View.Follow(new(64, 3000, 560, 100)));
        Assert.Equal(0, _stage.View.ToBoard(default).Y);
    }

    [Fact]
    public async Task A_board_that_cannot_be_shown_again_keeps_what_was_typed()
    {
        await Open("one");
        Type(On("b1"), "two");
        _window.FailToShow = new InvalidOperationException("No place");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _stage.OpenAsync(Screen, null, default).WaitAsync(Long));
        Assert.Null(_ui.Get(() => _window.Tools.Text));
        Assert.Equal([Note("two")], _stage.Sight.Blocks.Select(b => b.Content));
        await _keeper.FlushAsync();
        Assert.Contains("two", Texts(_keeper.PathOf(_stage.Sight.Id)!));
    }

    [Fact]
    public async Task While_a_word_is_put_together_Escape_is_not_for_the_board()
    {
        await Open("one");
        Type(On("b1"), "two");
        Assert.Equal((true, false), (_stage.OwnsEscape, _stage.IsComposing));
        _window.IsComposing = true;
        Assert.Equal((false, true), (_stage.OwnsEscape, _stage.IsComposing));
        _stage.Close();
        Assert.False(_stage.IsComposing);
    }

    [Theory]
    [InlineData("close")]
    [InlineData("new")]
    [InlineData("button")]
    [InlineData("quit")]
    [InlineData("list")]
    [InlineData("choose")]
    public async Task What_is_in_an_open_text_box_is_never_lost(string how)
    {
        await Open("one");
        Type(On("b1"), "two");
        var id = _stage.Sight.Id;
        switch (how)
        {
            case "close":
                _stage.Close();
                break;
            case "new":
                _stage.StartNew();
                break;
            case "button":
                _window.AskForNew();
                break;
            case "quit":
                await _stage.SaveAsync(isQuitting: true);
                break;
            case "list":
                _window.AskForList();
                break;
            case "choose":
                var other = new BoardState(Guid.NewGuid(), "Other", default, new(1536, 960), [], [new([new(1, 1)], "#FFFFFF", 3)], []);
                _keeper.Keep(other);
                await _keeper.FlushAsync();
                _window.AskForList();
                Eventually(() => _window.List is not null);
                Type(Empty, "mine");
                _window.Choose(_window.List!.Boards.Single(b => b.Path == _keeper.PathOf(other.Id)));
                break;
        }

        Eventually(() => _keeper.PathOf(id) is { } path && Texts(path).Contains("two") && (how != "choose" || Texts(path).Contains("mine")));
        if (how is "new" or "button")
        {
            Eventually(() => _stage.Sight.Id != id && _stage.Sight.Blocks.Count == 0);
        }
    }

    [Fact]
    public async Task The_button_for_a_new_board_waits_for_the_end_of_the_answer()
    {
        await Open("one");
        var ended = new TaskCompletionSource();
        _stage.EndsAnswer = () => ended.Task;
        var id = _stage.Sight.Id;
        _window.AskForNew();
        _ui.Do(() => { });
        Assert.Equal(id, _stage.Sight.Id);
        ended.SetResult();
        Eventually(() => _stage.Sight.Id != id);
    }

    [Fact]
    public async Task Escape_leaves_the_text_box_first_and_then_the_list()
    {
        await Open("one");
        Assert.False(_stage.Escape());
        _window.AskForList();
        Eventually(() => _window.List is not null);
        Type(On("b1"), "two");
        Assert.True(_stage.Escape());
        Eventually(() => _ui.Get(() => _window.Tools.Text) is null);
        Assert.Equal([Note("one")], _stage.Sight.Blocks.Select(b => b.Content));
        Assert.NotNull(_window.List);
        Assert.True(_stage.Escape());
        Eventually(() => _window.List is null);
        Assert.False(_stage.Escape());
        Assert.True(_stage.IsOpen);
    }

    /// <summary>A second press can come before the thread of the windows has closed the box.</summary>
    [Fact]
    public async Task Each_press_of_Escape_counts_once()
    {
        await Open("one");
        Type(On("b1"), "two");
        bool[] taken = [];
        _ui.Do(() => taken = [_stage.Escape(), _stage.Escape()]);
        Assert.Equal([true, false], taken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Undo_never_brings_back_what_cannot_be_drawn(bool byVoice)
    {
        await Open("one");

        // Something else happens before it is taken back.
        _window.Refusing = () => _ui.Do(() => _stage.Current.Pin("b1", new(5, 6)));
        await _stage.WriteAsync(_answer, Note(StandInWindow.Impossible), default).WaitAsync(Long);
        _window.Refusing = null;
        Eventually(() => _stage.Sight.Blocks.Count == 1);
        Undo();
        Assert.Equal(["b1"], _stage.Sight.Blocks.Select(b => b.Id));
        Assert.Null(_ui.Get(() => _stage.Current.State.Blocks[0].PinnedAt));
        Undo();
        Assert.Empty(_stage.Sight.Blocks);

        void Undo() => _ui.Do(() =>
        {
            if (byVoice)
            {
                _stage.Current.Undo();
            }
            else
            {
                _window.Tools.Key(VirtualKey.Z, VirtualKeyModifiers.Control);
            }
        });
    }

    [Fact]
    public async Task The_window_hears_when_the_teacher_writes()
    {
        await Open();
        Assert.False(_window.TeacherWrites);
        using var cancel = new CancellationTokenSource();
        var writing = _stage.WriteAsync(_answer, Note("one"), cancel.Token);
        Eventually(() => _window.TeacherWrites);
        await cancel.CancelAsync();
        await writing.WaitAsync(Long);
        Eventually(() => !_window.TeacherWrites);
        _ = _stage.WriteAsync(_answer, Note("two"), default);
        Eventually(() => _window.TeacherWrites);
        _stage.Close();
        Eventually(() => !_window.TeacherWrites);
    }

    [Fact]
    public async Task The_pen_stays_in_the_hand_on_a_new_board()
    {
        await Open("one");
        var before = _window.Tools;
        _ui.Do(() => before.Tool = BoardTool.Pen);
        _stage.StartNew();
        Eventually(() => _ui.Get(() => _window.Tools) != before);
        Assert.Equal(BoardTool.Pen, _ui.Get(() => _window.Tools.Tool));
    }

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private static CancellationToken Soon() => new CancellationTokenSource(200).Token;

    private static IEnumerable<string> Texts(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return [.. BoardFile.Read(file).Blocks.Select(b => b.Content).OfType<BoardText>().Select(t => t.Text)];
    }

    /// <summary>How many steps the board made meanwhile.</summary>
    private int Steps(Action meanwhile)
    {
        var changes = 0;
        void Count() => changes++;
        _ui.Do(() => _stage.Current.Changed += Count);
        meanwhile();
        _ui.Do(() => _stage.Current.Changed -= Count);
        return changes;
    }

    private async Task Open(params string[] notes)
    {
        await _stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        _ui.Do(() =>
        {
            foreach (var note in notes)
            {
                _stage.Current.Add(_answer, Writer.Teacher, Note(note));
            }
        });
        Eventually(() => _window.Shown?.Blocks.Count == notes.Length && _stage.View.Blocks.Count == notes.Length);
    }

    private Pt On(string block)
    {
        var area = _stage.View.Blocks.Single(b => b.Id == block).Area;
        return _stage.View.ToWindow(new(area.X + 10, area.Y + 10));
    }

    private void Type(Pt at, string text) => _ui.Do(() =>
    {
        _window.Tools.DoubleClick(at);
        _window.Tools.Text!.Typed = text;
    });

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
