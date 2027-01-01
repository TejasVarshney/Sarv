// The token given to WriteAsync finishes a block. It does not stop a test.
#pragma warning disable xUnit1051
using System.Diagnostics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Fakes;
using Sarv.Ink;

namespace Sarv.Board.Tests;

/// <summary>The AI writes a block anew, as after "make it shorter".</summary>
public sealed class BoardChangeTests : IDisposable
{
    private static readonly MonitorInfo Screen = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1200), 1.25, true);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);
    private static readonly Picture Cell = new("Plant cell", "A plant cell");
    private static readonly PictureData Leaf = new([1], 10, 4, "Name, CC0", null);

    private readonly ManualTime _time = new();
    private readonly FakeSettings _settings = new();
    private readonly OneThread _ui = new();
    private readonly StandInWindow _window = new();
    private readonly StandInPictures _pictures = new();
    private readonly BoardStage _stage;

    public BoardChangeTests() =>
        _stage = new(_ui.Queue, _settings, _time, _ => _window) { Words = SomeWords.All, PictureFinder = _pictures };

    public void Dispose()
    {
        _stage.Dispose();
        _ui.Dispose();
    }

    [Fact]
    public async Task The_old_block_is_wiped_in_200_ms_and_the_new_one_written()
    {
        await Open(Note("long"), Note("below"));
        _window.Heights["b1"] = 40;
        var changing = Change("b1", Note("short"));
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: 0 }, _]);
        Assert.Equal(Note("short"), _stage.Sight.Blocks[0].Content);
        Advance(0.1);
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: > 0.5 and < 1, IsSettled: false, Since: null }, _]);

        // Until it is gone it has its place, so nothing below it moves.
        Assert.Equal((Note("long"), 188), (_window.Shown!.Blocks[0].Block.Content, _window.Shown.Blocks[1].At.Y));
        Assert.True(_window.TeacherWrites);
        Advance(0.11);
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: null, Since.TotalSeconds: < 0.05 }, _]);
        Assert.Equal(Note("short"), _window.Shown!.Blocks[0].Block.Content);
        Assert.False(changing.IsCompleted);
        Advance(0.5);
        Eventually(() => _window.Shown?.Blocks is [{ Since.TotalSeconds: > 0.45 }, { At.Y: 128, IsMoving: false }]);
        Advance(0.5);
        await changing.WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks is [{ IsSettled: true }, _] && !_window.TeacherWrites);
    }

    [Fact]
    public async Task A_pinned_block_stays_in_its_place_with_its_strokes_and_undo_brings_the_old_one_back()
    {
        await Open(Note("one"), Note("two"));
        _ui.Do(() =>
        {
            _stage.Current.Pin("b2", new(700, 300));
            _stage.Current.AddStroke(new([new(1, 1), new(9, 9)], "#FFFFFF", 3), "b2");
        });
        var before = Block("b2");
        await Whole(Change("b2", Note("2")));
        Assert.Equal((before with { Content = Note("2") }, new Pt(700, 300)), (Block("b2"), _window.Shown!.Blocks[1].At));
        Assert.Equal(["b1", "b2"], _stage.Sight.Blocks.Select(b => b.Id));

        // One step, and the old one is there at once.
        _stage.Undo();
        Eventually(() => _window.Shown?.Blocks is [_, { Block.Content: BoardText { Text: "two" }, IsSettled: true }]);
        Assert.Equal(before, Block("b2"));
    }

    [Fact]
    public async Task What_the_student_wrote_is_the_teachers_once_it_is_written_anew()
    {
        await Open();
        _ui.Do(() => _stage.Current.Add(default, Writer.Student, Note("my own long note")));
        await Whole(Change("b1", Note("short")));
        Assert.Equal(Writer.Teacher, Block("b1").By);
    }

    [Fact]
    public async Task Without_motion_nothing_is_wiped()
    {
        _window.HasMotion = false;
        await Open(Note("long"));
        var from = _window.Frames.Count;
        var changing = Change("b1", Note("short"));
        Eventually(() => _window.Shown?.Blocks is [{ Since: not null, Block.Content: BoardText { Text: "short" } }]);
        Assert.All(_window.Frames.Skip(from), f => Assert.Null(f.Blocks[0].Wiped));
        await Whole(changing);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("question")]
    [InlineData("close")]
    [InlineData("new graphics")]
    public async Task In_the_middle_of_the_wiping_the_new_block_is_whole_at_once(string why)
    {
        await Open(Note("long"));
        using var cancel = new CancellationTokenSource();
        var changing = _stage.WriteAsync(Guid.NewGuid(), new Change("b1", Note("short")), cancel.Token);
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: not null }]);
        Advance(0.1);
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: > 0.5 }]);
        switch (why)
        {
            case "stop":
                await cancel.CancelAsync();
                break;
            case "question":
                _ = _stage.WriteAsync(Guid.NewGuid(), Note("next"), default);
                break;
            case "close":
                _stage.Close();
                break;
            default:
                _window.Fail = new InvalidOperationException("The graphics card is gone.");
                Advance(0.02);
                await changing.WaitAsync(Long);
                _window.Fail = null;
                Eventually(() => Advanced(0.5) && _window.Shown?.Blocks is [{ IsSettled: true }]);
                break;
        }

        await changing.WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: null, Since: null, Block.Content: BoardText { Text: "short" } }, ..]);
        Assert.Equal(Note("short"), _stage.Sight.Blocks[0].Content);
    }

    [Fact]
    public async Task On_a_closed_board_it_is_changed_at_once()
    {
        await Open(Note("long"));
        _stage.Close();
        Eventually(() => Advanced(0.1) && !_window.IsShown);
        await Change("b1", Note("short")).WaitAsync(Long);
        await _stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: null, Since: null, Block.Content: BoardText { Text: "short" } }]);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.5)]
    public async Task Undo_in_the_middle_brings_the_old_one_back_whole(double after)
    {
        await Open(Note("long"));
        var changing = Change("b1", Note("short"));
        Eventually(() => _window.Shown?.Blocks is [{ Wiped: not null }]);
        Advance(after);
        Eventually(() => after < 0.2 ? _window.Shown?.Blocks is [{ Wiped: > 0.5 }] : _window.Shown?.Blocks is [{ Since: not null }]);
        _ui.Do(() => _window.Tools.Undo());
        await changing.WaitAsync(Long);
        Eventually(() => _window.Shown?.Blocks is [{ IsSettled: true, Block.Content: BoardText { Text: "long" } }]);
    }

    [Fact]
    public async Task A_block_that_is_not_there_is_left_out()
    {
        await Open(Note("one"));
        await Change("b7", Note("short")).WaitAsync(Long);
        Assert.Equal([Note("one")], _stage.Sight.Blocks.Select(b => b.Content));
        Assert.True(_ui.Get(_stage.Current.Undo));
        Assert.False(_ui.Get(_stage.Current.Undo));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_cannot_be_drawn_leaves_the_old_block_there(bool whileClosed)
    {
        await Open(Note("one"));
        if (whileClosed)
        {
            _stage.Close();
            Eventually(() => Advanced(0.1) && !_window.IsShown);
        }

        await Whole(Change("b1", Note(StandInWindow.Impossible)));
        if (whileClosed)
        {
            await _stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        }

        Eventually(() => _window.Shown?.Blocks is [{ IsSettled: true, Block.Content: BoardText { Text: "one" } }]);
        Assert.Equal([Note("one")], _stage.Sight.Blocks.Select(b => b.Content));
        Assert.True(_ui.Get(_stage.Current.Undo));
        Assert.Empty(_ui.Get(() => _stage.Current.State.Blocks));
    }

    /// <summary>The student types in it at that moment.</summary>
    [Theory]
    [InlineData("my own", "my own")]
    [InlineData("long", "short")]
    [InlineData(null, "short")]
    public async Task An_open_text_wins_over_the_change(string? typed, string stays)
    {
        await Open(Note("long"));
        _ui.Do(() => _window.Tools.DoubleClick(_stage.View.ToWindow(new(74, 74))));
        Eventually(() => _window.Shown?.Blocks is [{ IsOpen: true }]);
        var from = _window.Frames.Count;
        await Change("b1", Note("short")).WaitAsync(Long);
        Assert.All(_window.Frames.Skip(from), f => Assert.Null(f.Blocks[0].Wiped));
        _ui.Do(() =>
        {
            if (typed is null)
            {
                _window.Tools.LeaveText();
                return;
            }

            _window.Tools.Text!.Typed = typed;
            _window.Tools.KeepText();
        });
        Eventually(() => _window.Shown?.Blocks is [{ IsOpen: false, IsSettled: true }]);
        Assert.Equal(Note(stays), _stage.Sight.Blocks[0].Content);
    }

    [Fact]
    public async Task A_change_to_a_picture_starts_its_search()
    {
        await Open(Note("one"));
        await Whole(Change("b1", Cell));
        Assert.Equal("Plant cell", _pictures[0].For);
        _pictures[0].Answer.SetResult(Leaf);
        Eventually(() => _window.Shown?.Blocks is [{ Block.Picture: not null }]);
        await Whole(Change("b1", Cell with { Search = "Nowhere" }));
        _pictures[1].Answer.SetResult(null);
        Eventually(() => _stage.Sight.Blocks is [{ Content: BoardText { Text: "A plant cell" } }]);
    }

    [Fact]
    public async Task Without_pictures_a_change_to_one_is_a_note()
    {
        await Open(Note("one"));
        _settings.Save(_settings.Current with { Pictures = false });
        await Whole(Change("b1", Cell));
        Assert.Equal((Note("A plant cell"), 0), (_stage.Sight.Blocks[0].Content, _pictures.Count));
    }

    [Fact]
    public async Task A_picture_that_is_changed_is_looked_for_no_more_until_undo()
    {
        await Open(Cell);
        var first = _pictures[0];
        await Whole(Change("b1", Note("a note")));
        Assert.True(first.Token.IsCancellationRequested);
        first.Answer.SetResult(Leaf);
        _stage.Undo();

        // Or its frame would stay empty.
        Assert.Equal("Plant cell", _pictures[1].For);
        _pictures[1].Answer.SetResult(Leaf);
        Eventually(() => _window.Shown?.Blocks is [{ Block.Picture: not null }]);
    }

    /// <summary>The same picture with other words below it is already on its way.</summary>
    [Fact]
    public async Task Another_caption_goes_on_with_the_same_search()
    {
        await Open(Cell);
        await Whole(Change("b1", Cell with { Caption = "A cell" }));
        Assert.Equal((1, false), (_pictures.Count, _pictures[0].Token.IsCancellationRequested));
        _pictures[0].Answer.SetResult(Leaf);
        Eventually(() => _window.Shown?.Blocks is [{ Block: { Picture: not null, Content: Picture { Caption: "A cell" } } }]);
    }

    [Fact]
    public async Task Turning_pictures_off_stops_the_searches_at_once()
    {
        await Open(Cell, Note("one"), Cell with { Search = "Leaf", Caption = "A leaf" }, Cell with { Search = "Root", Caption = "A root" });
        _pictures[2].Answer.SetResult(Leaf);
        Eventually(() => Block("b4").Picture is not null);
        await Whole(Change("b3", Note("changed")));
        _settings.Save(_settings.Current with { Pictures = false });
        Eventually(() => _stage.Sight.Blocks[0].Content is BoardText);
        Assert.Equal([Note("A plant cell"), Note("one"), Note("changed"), Cell with { Search = "Root", Caption = "A root" }], _stage.Sight.Blocks.Select(b => b.Content));
        Assert.True(_pictures[0].Token.IsCancellationRequested && _pictures[1].Token.IsCancellationRequested);

        // Nobody looks for the one that comes back with undo.
        _stage.Undo();
        Eventually(() => _stage.Sight.Blocks[2].Content == Note("A leaf"));
        Assert.Equal(3, _pictures.Count);
    }

    [Fact]
    public async Task Old_news_of_the_settings_that_comes_last_changes_nothing()
    {
        await Open(Note("one"));
        var older = _settings.Current;
        _settings.Save(older with { LightBoard = true });
        Eventually(() => _window.Chalk == Chalk.Light && _window.Shown?.Look.Chalk == Chalk.Light);
        _settings.TellLate(older);
        await Whole(_stage.WriteAsync(default, Note("two"), default));
        Assert.Equal((Chalk.Light, Chalk.Light), (_window.Chalk, _window.Shown!.Look.Chalk));
    }

    /// <summary>Else the board would show nothing new any more.</summary>
    [Fact]
    public async Task A_fault_while_a_picture_is_given_up_does_not_stop_the_board()
    {
        await Open(Cell);
        _ui.Do(() =>
        {
            _settings.Save(_settings.Current with { Pictures = false });
            _stage.Current.Changed += Fail;
            Assert.Throws<InvalidOperationException>(() => _stage.Current.Add(default, Writer.Student, Note("one")));
            _stage.Current.Changed -= Fail;
            _stage.Current.Add(default, Writer.Student, Note("two"));
        });
        Eventually(() => _window.Shown?.Blocks is [_, _, { Block.Content: BoardText { Text: "two" } }]);

        static void Fail() => throw new InvalidOperationException("A fault.");
    }

    private static BoardText Note(string text) => new(BoardTextKind.Note, text);

    private async Task Open(params ScriptCommand[] blocks)
    {
        await _stage.OpenAsync(Screen, null, default).WaitAsync(Long);
        foreach (var block in blocks)
        {
            await Whole(_stage.WriteAsync(default, block, default));
        }

        Eventually(() => Advanced(0.5) && _window.Shown is { Opacity: 1, IsMoving: false } f && f.Blocks.Count == blocks.Length);
    }

    private Task Change(string block, ScriptCommand to) => _stage.WriteAsync(Guid.NewGuid(), new Change(block, to), default);

    private async Task Whole(Task writing)
    {
        Eventually(() => Advanced(0.3) && writing.IsCompleted);
        await writing;
        _ui.Do(() => { });
    }

    private BoardBlock Block(string id) => _ui.Get(() => _stage.Current.State.Blocks.Single(b => b.Id == id));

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
