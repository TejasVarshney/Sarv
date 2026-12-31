// The token given to DrawAsync completes a drawing. It does not stop a test.
#pragma warning disable xUnit1051
using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Fakes;
using Sarv.Windows;

namespace Sarv.Overlay.Tests;

public sealed class DrawingStageTests : IDisposable
{
    private const long Browser = 1, Other = 2;
    private static readonly MonitorInfo Left = new(@"\\.\DISPLAY1", new(0, 0, 2000, 1000), 1, true);
    private static readonly MonitorInfo Right = new(@"\\.\DISPLAY2", new(2000, 0, 2000, 1000), 1, false);
    private static readonly RectD BrowserThen = new(100, 100, 800, 600);
    private static readonly Circle C = new(new(300, 300), 50, 50, "Nucleus", null);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    private readonly ManualTime _time = new();
    private readonly FakeWindowTracker _windows = new();
    private readonly FakeSettings _settings = new(new() { DrawingsFollow = true });
    private readonly List<StandInCanvas> _canvases = [];
    private readonly DrawingStage _stage;
    private List<MonitorInfo> _monitors = [Left, Right];
    private Exception? _canvasFailure;
    private Exception? _monitorFailure;

    public DrawingStageTests()
    {
        _windows.Set(new WindowPlace(Browser, BrowserThen, false));
        _stage = new(_windows, _ => new NoFrames(), _settings, _time, () => _monitorFailure is { } fault ? throw fault : _monitors, monitor =>
        {
            if (_canvasFailure is { } failure)
            {
                throw failure;
            }

            lock (_canvases)
            {
                _canvases.Add(new(monitor));
                return _canvases[^1];
            }
        });
    }

    [Fact]
    public async Task A_drawing_is_made_by_hand_and_ends_when_the_pen_has_finished()
    {
        var answer = Begin();
        var drawing = _stage.DrawAsync(answer, C, default);
        Eventually(() => Shown(Left).Count == 1);
        Advance(0.3);
        Eventually(() => Shown(Left) is [{ SinceStart.TotalSeconds: > 0.2 }]);
        Assert.False(drawing.IsCompleted);
        Advance(5);
        Eventually(() => drawing.IsCompleted);
        await drawing;
        var item = Assert.Single(_stage.Items);
        Assert.Equal((answer, (ScriptCommand)C, (ScriptCommand)C, DrawnState.Visible), (item.Answer, item.Command, item.AsMade, item.State));
        Assert.True(_stage.HasDrawings);
    }

    [Fact]
    public async Task One_overlay_for_each_monitor_that_has_drawings()
    {
        await Draw(Begin(), C);
        Assert.Equal([Left], Canvases.Select(c => c.Monitor));
        Assert.True(Canvas(Left).IsVisible);
        await Draw(Begin(picture: Picture(Right)), C with { Center = new(3000, 300) });
        Assert.Equal([Left, Right], Canvases.Select(c => c.Monitor));
        Assert.Single(Shown(Right));
        _stage.UndoLast();
        Eventually(() => Advanced(0.1) && !Canvas(Right).IsVisible);
        Assert.True(Canvas(Left).IsVisible);
    }

    [Fact]
    public async Task A_window_that_moves_takes_its_drawing_along_in_the_next_frame()
    {
        await Draw(Begin(), C);
        _windows.Set(new WindowPlace(Browser, BrowserThen with { X = 140, Y = 90 }, false));

        // The clock stands still, so this is one frame.
        Eventually(() => Shown(Left) is [{ Shift: { X: 40, Y: -10 }, Opacity: 1 }]);
    }

    /// <summary>The owner's wish of 2027-01-01, until following works better.</summary>
    [Fact]
    public async Task Without_following_a_drawing_stays_on_its_spot_until_it_is_cleared()
    {
        _settings.Save(new() { DrawingsFollow = false });
        await Draw(Begin(), C);
        WindowPlace[][] happenings =
        [
            [new(Browser, BrowserThen with { X = 140, Y = 90 }, false)], [new(Browser, BrowserThen, true)],
            [new(Other, new(0, 0, 2000, 1000), false), new(Browser, BrowserThen, false)], [],
        ];
        foreach (var windows in happenings)
        {
            _windows.Set(windows);
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Advance(1);
            Assert.True(Shown(Left) is [{ Shift: { X: 0, Y: 0 }, Scale: 1, Opacity: 1 }]);
            Assert.Equal(DrawnState.Visible, Assert.Single(_stage.Items).State);
        }

        // Also when the window moved before the pen began.
        var late = Begin();
        _windows.Set(new WindowPlace(Browser, BrowserThen with { Y = 180 }, false));
        await Draw(late, C);
        Assert.Equal(new Pt(300, 300), Assert.IsType<Circle>(_stage.Items[^1].Command).Center);
        _stage.Clear();
        Eventually(() => Advanced(0.1) && !Canvas(Left).IsVisible);
    }

    [Fact]
    public async Task Items_say_where_a_moved_drawing_is_now()
    {
        await Draw(Begin(), C);
        var changes = 0;
        _stage.Changed += () => changes++;
        _windows.Set(new WindowPlace(Browser, BrowserThen with { X = 140 }, false));
        Eventually(() => _stage.Items is [{ Command: Circle { Center.X: 340 }, AsMade: Circle { Center.X: 300 } }]);
        Eventually(() => changes > 0);
    }

    [Fact]
    public async Task A_window_moved_since_the_picture_gets_the_drawing_where_it_is_now()
    {
        var answer = Begin();
        _windows.Set(new WindowPlace(Browser, BrowserThen with { Y = 180 }, false));
        await Draw(answer, C);
        Assert.Equal(new Pt(300, 380), Assert.IsType<Circle>(_stage.Items[0].Command).Center);
        Assert.Equal(new Pt(0, 80), Shown(Left)[0].Shift);
    }

    [Theory]
    [InlineData(true, DrawnState.WindowHidden)]
    [InlineData(false, DrawnState.WindowClosed)]
    public async Task A_window_closed_or_minimised_since_the_picture_shows_nothing(bool exists, DrawnState state)
    {
        var answer = Begin();
        _windows.Set(exists ? [new(Browser, BrowserThen, true)] : []);
        await Draw(answer, C);
        Assert.Equal(state, _stage.Items[0].State);
        Assert.All(Canvases.SelectMany(c => c.Frames), Assert.Empty);
    }

    [Fact]
    public async Task A_window_opened_over_the_spot_while_thinking_does_not_get_the_drawing()
    {
        var answer = Begin();
        _windows.Set(new(Other, new(200, 200, 300, 300), false), new(Browser, BrowserThen, false));
        await Draw(answer, C);
        Assert.Equal(DrawnState.WindowHidden, _stage.Items[0].State);

        // It moves away without taking the drawing with it.
        _windows.Set(new(Other, new(1000, 200, 300, 300), false), new(Browser, BrowserThen, false));
        Eventually(() => _stage.Items[0] is { State: DrawnState.Visible, Command: Circle { Center.X: 300 } });
        Eventually(() => Advanced(0.05) && Shown(Left) is [{ Opacity: 1 }]);
    }

    [Fact]
    public async Task A_minimised_window_fades_its_drawing_out_and_back_in()
    {
        await Draw(Begin(), C);
        _windows.Set(new WindowPlace(Browser, BrowserThen, true));
        Eventually(() => _stage.Items[0].State == DrawnState.WindowHidden);
        Advance(0.06);
        Eventually(() => Shown(Left) is [{ Opacity: > 0 and < 1 }]);
        Eventually(() => Advanced(0.05) && Shown(Left).Count == 0 && !Canvas(Left).IsVisible);
        _windows.Set(new WindowPlace(Browser, BrowserThen, false));
        Eventually(() => Advanced(0.05) && Shown(Left) is [{ Opacity: 1 }] && Canvas(Left).IsVisible);
    }

    [Fact]
    public async Task Two_answers_undo_one_at_a_time()
    {
        var (first, second) = (Begin(), Begin());
        await Draw(first, C);
        await Draw(second, C with { Center = new(500, 300) });
        await Draw(second, new Underline(new(400, 400), new(500, 400), null));
        _stage.UndoLast();
        Assert.Equal([first], _stage.Items.Select(i => i.Answer));
        _stage.UndoLast();
        Assert.False(_stage.HasDrawings);
        _stage.UndoLast();
        Eventually(() => Advanced(0.05) && Shown(Left).Count == 0);
    }

    [Fact]
    public async Task Undo_skips_an_answer_without_drawings()
    {
        await Draw(Begin(), C);
        _stage.End(Begin());
        Begin();
        _stage.UndoLast();
        Assert.False(_stage.HasDrawings);
    }

    [Fact]
    public async Task Removing_an_answer_while_it_is_drawn_ends_it()
    {
        var (first, second) = (Begin(), Begin());
        await Draw(first, C);
        var drawing = _stage.DrawAsync(second, C, default);
        Eventually(() => _stage.Items.Count == 2);
        _stage.Remove(second);
        Eventually(() => drawing.IsCompleted);
        await drawing;
        Assert.Equal([first], _stage.Items.Select(i => i.Answer));
    }

    [Fact]
    public async Task Cancelling_completes_the_drawing_at_once()
    {
        var answer = Begin();
        using var cancel = new CancellationTokenSource();
        var drawing = _stage.DrawAsync(answer, C, cancel.Token);
        Eventually(() => Shown(Left).Count == 1);
        Advance(0.1);
        var clock = Stopwatch.StartNew();
        cancel.Cancel();
        Eventually(() => drawing.IsCompleted);
        await drawing;
        Assert.InRange(clock.ElapsedMilliseconds, 0, 50);

        // The clock stands still, and yet the whole drawing is there.
        using var ink = StageItem.Prepare(Shown(Left)[0].Item, Shown(Left)[0].Style);
        Eventually(() => Shown(Left)[0].SinceStart == ink.Duration);
    }

    [Fact]
    public async Task A_drawing_cancelled_before_it_starts_is_whole_too()
    {
        var answer = Begin();
        await _stage.DrawAsync(answer, C, new CancellationToken(true)).WaitAsync(Long);
        Eventually(() => Shown(Left) is [{ SinceStart.TotalSeconds: > 0.5 }]);
    }

    [Fact]
    public async Task Drawing_for_a_removed_answer_does_nothing()
    {
        var (removed, cleared) = (Begin(), Begin());
        _stage.Remove(removed);
        await _stage.DrawAsync(removed, C, default).WaitAsync(Long);
        _stage.Clear();
        await _stage.DrawAsync(cleared, C, default).WaitAsync(Long);
        await _stage.DrawAsync(Guid.NewGuid(), C, default).WaitAsync(Long);
        _stage.End(cleared);
        Assert.False(_stage.HasDrawings);
        Assert.All(Canvases.SelectMany(c => c.Frames), Assert.Empty);
    }

    [Fact]
    public async Task Clear_during_a_drawing_ends_DrawAsync()
    {
        var drawing = _stage.DrawAsync(Begin(), C, default);
        Eventually(() => Shown(Left).Count == 1);
        _stage.Clear();
        Assert.False(_stage.HasDrawings);
        Assert.Empty(_stage.Items);
        Eventually(() => drawing.IsCompleted);
        await drawing;
        Eventually(() => Advanced(0.05) && Shown(Left).Count == 0 && Canvas(Left).Forgotten.Count == 1);
    }

    [Fact]
    public async Task Commands_that_are_not_for_the_screen_draw_nothing()
    {
        await _stage.DrawAsync(Begin(), new Say("hello"), default).WaitAsync(Long);
        Assert.False(_stage.HasDrawings);
    }

    [Fact]
    public async Task Hidden_keeps_everything_and_shows_it_again()
    {
        var answer = Begin();
        await Draw(answer, C);
        _stage.Hidden = true;
        Eventually(() => Advanced(0.05) && !Canvas(Left).IsVisible);
        Assert.True(_stage.HasDrawings);

        // The answer goes on, unseen, and at its own speed.
        var second = _stage.DrawAsync(answer, C with { Center = new(600, 300) }, default);
        Eventually(() => _stage.Items.Count == 2);
        Assert.False(second.IsCompleted);
        Advance(5);
        Eventually(() => second.IsCompleted);
        await second;
        Assert.Empty(Shown(Left));
        _stage.Hidden = false;
        Eventually(() => Advanced(0.05) && Shown(Left) is [{ Opacity: 1 }, { Opacity: 1 }]);
    }

    [Fact]
    public async Task Changed_tells_of_everything_that_changed()
    {
        var seen = new List<(int, bool)>();
        _stage.Changed += () =>
        {
            lock (seen)
            {
                seen.Add((_stage.Items.Count, _stage.Hidden));
            }
        };
        await Draw(Begin(), C);
        Assert.Contains((1, false), seen);
        _stage.Hidden = true;
        Assert.Contains((1, true), seen);
        _stage.Clear();
        Assert.Contains((0, true), seen);
    }

    [Fact]
    public async Task Labels_keep_clear_of_each_other()
    {
        var answer = Begin();
        await Draw(answer, C);
        await Draw(answer, C);
        using var ink = new Ink.PreparedInk(C, 0, new("#FF3B6B", 1));
        var labels = Shown(Left).Select(i => new RectD(i.LabelAt.X, i.LabelAt.Y, ink.LabelSize.X, ink.LabelSize.Y)).ToList();
        Assert.Equal(0, labels[0].Intersect(labels[1]).Width);
    }

    /// <summary>The place an AI chose inside a large circle is free: only the line itself is taken.</summary>
    [Fact]
    public async Task A_label_may_stand_inside_a_large_shape()
    {
        var answer = Begin();
        await Draw(answer, new Circle(new(500, 400), 280, 250, null, null));
        var label = new PointedLabel("Cell", new(480, 380), null);
        await Draw(answer, label);
        Assert.Equal(label, _stage.Items[1].Command);
    }

    [Fact]
    public async Task A_pointed_label_off_the_screen_is_moved_onto_it()
    {
        await Draw(Begin(), new PointedLabel("Cell wall", new(1990, 990), new(1500, 800)));
        var at = Assert.IsType<PointedLabel>(_stage.Items[0].Command).At;
        Assert.True(at.X < 1950 && at.Y < 980, $"{at}");
        Assert.Equal(new Pt(1500, 800), ((PointedLabel)_stage.Items[0].Command).To);
    }

    [Fact]
    public async Task The_pen_has_the_colour_from_the_settings_and_the_monitors_scale()
    {
        _settings.Save(_settings.Current with { PenColour = "#00FF00" });
        var large = Left with { Scale = 1.5 };
        _monitors = [large];
        await Draw(Begin(picture: Picture(large)), C);
        Assert.Equal(new Ink.InkStyle("#00FF00", 1.5), Shown(Left)[0].Style);
    }

    [Fact]
    public async Task Overlays_can_be_left_out_of_a_capture_also_new_ones()
    {
        await Draw(Begin(), C);
        _stage.SetExcludedFromCapture(true);
        Assert.True(Canvas(Left).IsExcluded);
        await Draw(Begin(picture: Picture(Right)), C with { Center = new(3000, 300) });
        Assert.True(Canvas(Right).IsExcluded);
        _stage.SetExcludedFromCapture(false);
        Assert.All(Canvases, c => Assert.False(c.IsExcluded));
    }

    [Fact]
    public async Task A_drawing_that_fails_says_why_and_the_next_one_works()
    {
        _canvasFailure = new InvalidOperationException("No graphics card.");
        var answer = Begin();
        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => Draw(answer, C));
        Assert.Equal("No graphics card.", failed.Message);
        _canvasFailure = null;
        await Draw(answer, C with { Center = new(500, 300) });
        Eventually(() => Advanced(0.5) && Shown(Left).Count == 2);
    }

    [Fact]
    public async Task Nothing_is_rendered_while_nothing_changes()
    {
        var answer = Begin();
        for (var i = 0; i < 10; i++)
        {
            await Draw(answer, C with { Center = new(200 + (i * 50), 300) });
        }

        Eventually(() => Advanced(0.05) && Shown(Left) is { Count: 10 } all && all.All(i => i.Opacity == 1));
        var (frames, clock) = (0, Stopwatch.StartNew());
        Eventually(() => Settled(() => Canvas(Left).Frames.Count, ref frames, clock));
        for (var i = 0; i < 200; i++)
        {
            // The stage looks again whenever any window moves, also one that has nothing to do with the drawings.
            _windows.Set(new WindowPlace(Browser, BrowserThen, false), new WindowPlace(Other, new(1200 + i, 700, 100, 100), false));
            Advance(0.01);
            Thread.Sleep(1);
        }

        Assert.Equal(frames, Canvas(Left).Frames.Count);
    }

    [Fact]
    public async Task Still_drawings_are_drawn_again_after_MonitorChanged()
    {
        await Draw(Begin(), C);
        var clock = Stopwatch.StartNew();
        var frames = 0;
        Eventually(() => Settled(() => Canvas(Left).Frames.Count, ref frames, clock));
        Canvas(Left).ChangeMonitor();
        Eventually(() => Canvas(Left).Frames.Count > frames);
        Assert.Single(Shown(Left));
    }

    [Fact]
    public async Task An_unplugged_monitor_hides_its_drawings_and_they_return_with_it()
    {
        await Draw(Begin(picture: Picture(Right)), C with { Center = new(3000, 300) });
        await Draw(Begin(), C);
        _monitors = [Left];
        Canvas(Left).ChangeMonitor();
        Eventually(() => Advanced(0.05) && !Canvas(Right).IsVisible);
        Assert.Equal(2, _stage.Items.Count);
        Assert.False(_stage.Items[0].IsInSight);
        Assert.True(_stage.Items[1].IsInSight);
        Assert.True(Canvas(Left).IsVisible);
        _monitors = [Left, Right];
        Canvas(Left).ChangeMonitor();
        Eventually(() => Advanced(0.05) && Canvas(Right).IsVisible && Shown(Right) is [{ Opacity: 1 }]);
        Assert.Equal((DrawnState.Visible, _stage.Items[0].AsMade), (_stage.Items[0].State, _stage.Items[0].Command));
    }

    /// <summary>The list is also read again when a question begins, whether or not Windows has told of a change by then.</summary>
    [Fact]
    public async Task Drawings_are_placed_anew_whenever_the_list_of_monitors_is_another()
    {
        await Draw(Begin(picture: Picture(Right)), C with { Center = new(3000, 300) });
        _monitors = [Left];
        Begin();
        Eventually(() => !_stage.Items[0].IsInSight);
        _monitors = [Left, Right];
        Begin();
        Eventually(() => _stage.Items[0].IsInSight);
    }

    /// <summary>While there is no overlay yet, Windows tells nobody of a new monitor.</summary>
    [Fact]
    public async Task A_monitor_plugged_in_before_the_first_question_is_known()
    {
        var third = new MonitorInfo(@"\\.\DISPLAY3", new(4000, 0, 2000, 1000), 1, false);
        Thread.Sleep(50);
        _monitors = [Left, Right, third];
        await Draw(Begin(picture: Picture(third)), C with { Center = new(5000, 300) });
        Eventually(() => Advanced(0.05) && Shown(third) is [{ Opacity: 1 }] && Canvas(third).IsVisible);
    }

    /// <summary>It must not end the program, and it must not leave an answer waiting.</summary>
    [Fact]
    public async Task A_fault_on_the_drawing_thread_costs_only_the_drawing()
    {
        await Draw(Begin(), C);
        _monitorFailure = new InvalidOperationException("Windows does not tell.");
        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => Draw(Begin(), C with { Center = new(500, 300) }));
        Assert.Equal("Windows does not tell.", failed.Message);
        _monitorFailure = null;
        await Draw(Begin(), C with { Center = new(700, 300) });
        Eventually(() => Advanced(0.5) && Shown(Left).Count == 3);
    }

    /// <summary>An AI does not know how wide its text becomes.</summary>
    [Theory]
    [InlineData(1700)]
    [InlineData(1950)]
    [InlineData(1999)]
    public async Task Text_that_does_not_fit_beside_the_screens_edge_is_moved_and_shown(double x)
    {
        _windows.Set(new WindowPlace(Browser, Left.Bounds, false));
        await Draw(Begin(), new WrittenText("A long note in the margin", new(x, 300)));
        await Draw(Begin(), new PointedLabel("Another long note there", new(x, 500), null));
        Assert.Equal([DrawnState.Visible, DrawnState.Visible], _stage.Items.Select(i => i.State));
        Assert.Equal(2, Shown(Left).Count);
        Assert.Empty(Shown(Right));
    }

    [Fact]
    public async Task Text_belongs_to_the_window_it_begins_in()
    {
        _windows.Set(new WindowPlace(Browser, BrowserThen, false), new WindowPlace(Other, new(900, 100, 800, 600), false));
        await Draw(Begin(), new WrittenText("A long note in the margin", new(850, 300)));
        _windows.Set(new WindowPlace(Browser, BrowserThen with { Y = 150 }, false), new WindowPlace(Other, new(900, 100, 800, 600), false));
        Eventually(() => _stage.Items[0].Command is WrittenText { At.Y: 350 });
    }

    [Fact]
    public async Task Pictures_of_answers_without_drawings_are_let_go()
    {
        var picture = Remembered(out var answer);
        _stage.End(answer);
        Assert.True(Soon(() => Collected(picture)));

        var kept = Remembered(out answer);
        await Draw(answer, C);
        _stage.End(answer);
        Assert.False(Collected(kept));
        _stage.Clear();
        Assert.True(Soon(() => Advanced(0.1) && Collected(kept)));

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        WeakReference Remembered(out Guid id)
        {
            var made = Picture(Left);
            id = Begin(picture: made);
            return new(made);
        }

        static bool Collected(WeakReference it)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return !it.IsAlive;
        }
    }

    [Fact]
    public async Task Leaving_ends_what_is_being_drawn()
    {
        var drawing = _stage.DrawAsync(Begin(), C, default);
        Eventually(() => Shown(Left).Count == 1);
        _stage.Dispose();
        Eventually(() => drawing.IsCompleted);
        await drawing;
        Assert.All(Canvases, c => Assert.True(c.IsDisposed));
        _stage.Clear();
        await _stage.DrawAsync(Begin(), C, default).WaitAsync(Long);
    }

    public void Dispose() => _stage.Dispose();

    private StandInCanvas[] Canvases
    {
        get
        {
            lock (_canvases)
            {
                return [.. _canvases];
            }
        }
    }

    private StandInCanvas Canvas(MonitorInfo monitor) => Canvases.Last(c => c.Monitor.DeviceName == monitor.DeviceName);

    private IReadOnlyList<InkedItem> Shown(MonitorInfo monitor) =>
        Canvases.LastOrDefault(c => c.Monitor.DeviceName == monitor.DeviceName)?.Shown ?? [];

    private ScreenPicture Picture(MonitorInfo monitor) => FakeScreenReader.PictureOf(monitor) with { Windows = _windows.All() };

    private Guid Begin(ScreenPicture? picture = null)
    {
        var answer = Guid.NewGuid();
        _stage.Begin(answer, picture ?? Picture(Left));
        return answer;
    }

    /// <summary>Draws it to the end.</summary>
    private async Task Draw(Guid answer, ScriptCommand command)
    {
        var drawing = _stage.DrawAsync(answer, command, default);
        Eventually(() => Advanced(0.2) && drawing.IsCompleted);
        await drawing;
    }

    private void Advance(double seconds) => _time.Advance(TimeSpan.FromSeconds(seconds));

    private bool Advanced(double seconds)
    {
        Advance(seconds);
        return true;
    }

    private bool Soon(Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < Long; Thread.Sleep(2))
        {
            // A timer that was set too late rings at once on a real clock. This clock has to be told.
            Advance(0);
            if (done())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the number has stayed the same for a while.</summary>
    private static bool Settled(Func<int> count, ref int last, Stopwatch clock)
    {
        if (count() is var now && now != last)
        {
            last = now;
            clock.Restart();
        }

        return clock.ElapsedMilliseconds > 100;
    }

    private void Eventually(Func<bool> done) => Assert.True(Soon(done), "It did not happen within 5 s.");

    /// <summary>A screen that cannot be read, so that only the windows count.</summary>
    private sealed class NoFrames : IFrameSource
    {
        public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
        {
            frame = null;
            Thread.Sleep(5);
            return FrameStatus.AccessLost;
        }

        public void Dispose()
        {
        }
    }
}
