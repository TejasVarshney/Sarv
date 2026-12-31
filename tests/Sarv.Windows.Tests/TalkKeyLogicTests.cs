using Sarv.Core.Listening;
using Sarv.Fakes;
using Sarv.Windows.Keys;
using static Sarv.Core.Listening.TalkKeyEvent;

namespace Sarv.Windows.Tests;

public sealed class TalkKeyLogicTests : IDisposable
{
    private const ushort LeftCtrl = 0xA2, RightCtrl = 0xA3, LeftAlt = 0xA4, RightAlt = 0xA5, LeftShift = 0xA0, LeftWin = 0x5B, C = 0x43, Escape = 0x1B;

    private readonly ManualTime _time = new();
    private readonly HashSet<ushort> _reallyDown = [];
    private readonly TalkKeyLogic _logic;
    private readonly List<TalkKeyEvent> _events = [];
    private int _escapes;

    public TalkKeyLogicTests()
    {
        _logic = new TalkKeyLogic(_time, _reallyDown.Contains);
        _logic.Happened += _events.Add;
        _logic.EscapePressed += () => _escapes++;
    }

    public void Dispose() => _logic.Dispose();

    [Theory]
    [InlineData(LeftCtrl)]
    [InlineData(LeftAlt)]
    public void Held_200_ms_starts_and_letting_go_releases(ushort firstUp)
    {
        Down(LeftCtrl);
        Assert.Empty(_events);
        Down(LeftAlt);
        Assert.Equal([Pressed], _events);
        Wait(199);
        Assert.Equal([Pressed], _events);
        Wait(1);
        Assert.Equal([Pressed, Started], _events);
        Wait(5000);
        Up(firstUp);
        Assert.Equal([Pressed, Started, Released], _events);
        Up(firstUp == LeftCtrl ? LeftAlt : LeftCtrl);
        Wait(1000);
        Assert.Equal([Pressed, Started, Released], _events);
    }

    [Fact]
    public void Let_go_before_200_ms_is_nothing()
    {
        Down(LeftCtrl, LeftAlt);
        Wait(150);
        Up(LeftAlt);
        Wait(1000);
        Assert.Equal([Pressed, Cancelled], _events);
    }

    [Fact]
    public void A_second_short_press_does_not_start_early()
    {
        Down(LeftCtrl, LeftAlt);
        Wait(150);
        Up(LeftAlt);
        Down(LeftAlt);
        Wait(100);
        Assert.Equal([Pressed, Cancelled, Pressed], _events);
        Wait(100);
        Assert.Equal([Pressed, Cancelled, Pressed, Started], _events);
    }

    [Theory]
    [InlineData(100, new[] { Pressed, Cancelled })]
    [InlineData(300, new[] { Pressed, Started, Cancelled })]
    public void Another_key_cancels_and_nothing_more_comes_until_both_keys_are_up(int after, TalkKeyEvent[] expected)
    {
        Down(LeftCtrl, LeftAlt);
        Wait(after);
        Down(C);
        Assert.Equal(expected, _events);
        Up(C);
        Wait(1000);
        Up(LeftAlt);
        Down(LeftAlt);
        Wait(1000);
        Assert.Equal(expected, _events);

        Up(LeftAlt, LeftCtrl);
        Down(LeftCtrl, LeftAlt);
        Assert.Equal([.. expected, Pressed], _events);
    }

    [Fact]
    public void A_key_that_is_held_already_makes_it_another_shortcut()
    {
        Down(LeftShift, LeftCtrl, LeftAlt);
        Up(LeftShift);
        Wait(1000);
        Assert.Empty(_events);
    }

    /// <summary>Windows sends a left Ctrl of its own before it. Some keyboards call the key plain Alt, marked as extended.</summary>
    [Theory]
    [InlineData(RightAlt)]
    [InlineData(LeftAlt)]
    [InlineData(0x12)]
    public void AltGr_never_starts(ushort name)
    {
        Down(LeftCtrl);
        _logic.Key(name, down: true, extended: true, injected: false);
        Wait(1000);
        _logic.Key(name, down: false, extended: true, injected: false);
        Up(LeftCtrl);
        Assert.Empty(_events);
    }

    [Fact]
    public void Right_Alt_with_a_held_left_Ctrl_never_starts()
    {
        Down(LeftCtrl);
        Wait(500);
        Down(RightAlt);
        Wait(1000);
        Assert.Empty(_events);
    }

    [Fact]
    public void Right_Alt_is_another_key_while_talking()
    {
        Down(LeftCtrl, LeftAlt);
        Wait(300);
        Down(RightAlt);
        Assert.Equal([Pressed, Started, Cancelled], _events);
    }

    [Fact]
    public void Right_Ctrl_with_left_Alt_works()
    {
        Down(LeftAlt, RightCtrl);
        Wait(200);
        Up(RightCtrl);
        Assert.Equal([Pressed, Started, Released], _events);
    }

    [Fact]
    public void Repeats_of_a_held_key_change_nothing()
    {
        Down(LeftCtrl, LeftAlt);
        for (var i = 0; i < 20; i++)
        {
            Wait(30);
            Down(LeftAlt);
        }

        Assert.Equal([Pressed, Started], _events);
    }

    /// <summary>As when Ctrl+Alt+Del, the lock screen or a window with more rights takes over.</summary>
    [Theory]
    [InlineData(300, new[] { Pressed, Started, Released })]
    [InlineData(50, new[] { Pressed, Cancelled })]
    public void A_missed_key_up_is_noticed(int heldFor, TalkKeyEvent[] expected)
    {
        Down(LeftCtrl, LeftAlt);
        Wait(heldFor);
        _reallyDown.Clear();
        Wait(200);
        Assert.Equal(expected, _events);

        Down(LeftCtrl, LeftAlt);
        Wait(200);
        Assert.Equal([.. expected, Pressed, Started], _events);
    }

    [Fact]
    public void One_check_that_says_up_is_not_enough()
    {
        Down(LeftCtrl, LeftAlt);
        Wait(290);
        _reallyDown.Clear();
        Wait(20);
        _reallyDown.UnionWith([LeftCtrl, LeftAlt]);
        Wait(500);
        Assert.Equal([Pressed, Started], _events);
    }

    [Fact]
    public void A_missed_key_up_after_a_cancel_does_not_leave_the_key_dead()
    {
        Down(LeftCtrl, LeftAlt);
        Wait(300);
        Down(C);
        _reallyDown.Clear();
        Wait(300);
        _events.Clear();
        Down(LeftCtrl, LeftAlt);
        Wait(200);
        Assert.Equal([Pressed, Started], _events);
    }

    [Fact]
    public void Other_keys_whose_key_up_was_missed_do_not_leave_the_key_dead()
    {
        Down(LeftWin, C);
        _reallyDown.Clear();
        Down(LeftCtrl, LeftAlt);
        Assert.Equal([Pressed], _events);
    }

    [Fact]
    public void Alt_alone_is_nothing_after_a_missed_key_up_of_Ctrl()
    {
        Down(LeftCtrl);
        _reallyDown.Clear();
        Down(LeftAlt);
        Wait(1000);
        Assert.Empty(_events);
    }

    [Fact]
    public void Paused_gives_no_events()
    {
        _logic.WatchEscape = true;
        _logic.Paused = true;
        Down(Escape);
        Up(Escape);
        Down(LeftCtrl, LeftAlt);
        Wait(1000);
        _logic.Paused = false;
        Wait(1000);
        Up(LeftAlt, LeftCtrl);
        Assert.Empty(_events);
        Assert.Equal(0, _escapes);

        Down(LeftCtrl, LeftAlt);
        Assert.Equal([Pressed], _events);
    }

    [Fact]
    public void Pausing_while_talking_cancels()
    {
        Down(LeftCtrl, LeftAlt);
        Wait(300);
        _logic.Paused = true;
        Assert.Equal([Pressed, Started, Cancelled], _events);
        Up(LeftCtrl, LeftAlt);
        Assert.Equal([Pressed, Started, Cancelled], _events);
    }

    [Fact]
    public void Changing_the_shortcut_while_held_cancels()
    {
        Down(LeftCtrl, LeftAlt);
        Wait(300);
        _logic.Shortcut = TalkShortcut.CtrlShift;
        Assert.Equal([Pressed, Started, Cancelled], _events);
        Up(LeftCtrl, LeftAlt);
        _events.Clear();
        Down(LeftCtrl, LeftAlt);
        Up(LeftCtrl, LeftAlt);
        Assert.Empty(_events);
        Down(LeftCtrl, LeftShift);
        Assert.Equal([Pressed], _events);
    }

    [Fact]
    public void Saving_settings_with_the_same_shortcut_changes_nothing()
    {
        Down(LeftCtrl, LeftAlt);
        _logic.Shortcut = TalkShortcut.CtrlAlt;
        Wait(200);
        Assert.Equal([Pressed, Started], _events);
    }

    [Fact]
    public void Ctrl_and_the_Windows_key_work_when_chosen()
    {
        _logic.Shortcut = TalkShortcut.CtrlWin;
        Down(LeftWin, LeftCtrl);
        Wait(200);
        Up(LeftWin);
        Assert.Equal([Pressed, Started, Released], _events);
    }

    [Fact]
    public void Escape_only_while_watched()
    {
        Down(Escape);
        Up(Escape);
        Assert.Equal(0, _escapes);
        _logic.WatchEscape = true;
        Down(Escape);
        Down(Escape);
        Up(Escape);
        Assert.Equal(1, _escapes);
    }

    [Fact]
    public void Injected_keys_are_ignored()
    {
        _logic.WatchEscape = true;
        foreach (var key in new[] { LeftCtrl, LeftAlt, Escape })
        {
            _logic.Key(key, down: true, extended: false, injected: true);
        }

        Wait(1000);
        Assert.Empty(_events);
        Assert.Equal(0, _escapes);

        Down(LeftCtrl, LeftAlt);
        _logic.Key(C, down: true, extended: false, injected: true);
        Wait(200);
        Assert.Equal([Pressed, Started], _events);
    }

    private void Down(params ushort[] keys)
    {
        foreach (var key in keys)
        {
            _reallyDown.Add(key);
            _logic.Key(key, down: true, extended: key is RightCtrl or RightAlt or LeftWin, injected: false);
        }
    }

    private void Up(params ushort[] keys)
    {
        foreach (var key in keys)
        {
            _reallyDown.Remove(key);
            _logic.Key(key, down: false, extended: key is RightCtrl or RightAlt or LeftWin, injected: false);
        }
    }

    private void Wait(int milliseconds) => _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
}
