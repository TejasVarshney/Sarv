using System.Collections.Concurrent;
using Sarv.Fakes;
using Sarv.Windows.Keys;

namespace Sarv.Windows.Tests;

/// <summary>Keys are fed in; no test presses a real one.</summary>
public sealed class EscapeKeyTests : IDisposable
{
    private const ushort Escape = 0x1B, Ctrl = 0x11, Alt = 0x12, Win = 0x5B;

    private readonly ManualTime _time = new();
    private readonly HashSet<ushort> _reallyDown = [];
    private readonly BlockingCollection<bool> _presses = [];
    private readonly TalkKey _key;
    private bool _isOurs = true;
    private int _asked;

    public EscapeKeyTests()
    {
        _key = new(_time, watchKeyboard: false, _reallyDown.Contains)
        {
            WatchEscape = true,
            KeepsEscape = () =>
            {
                _asked++;
                return _isOurs;
            },
        };
        _key.EscapePressed += _presses.Add;
    }

    public void Dispose()
    {
        _key.Dispose();
        _presses.Dispose();
    }

    [Fact]
    public void A_press_for_us_is_kept_with_its_repeats_and_its_release()
    {
        Assert.True(Down());
        Assert.True(Next());

        // The board closes with the first press, while the key is still held.
        (_isOurs, _key.WatchEscape) = (false, false);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(Down());
        _time.Advance(TimeSpan.FromMilliseconds(30));
        Assert.True(Down());
        Assert.True(Up());
        Assert.Equal(1, _asked);

        // The next one is for the student's app.
        Assert.False(Down());
        Assert.False(Up());
        NoMore();
    }

    [Fact]
    public void A_press_for_another_window_goes_on_to_it_and_is_told_of()
    {
        _isOurs = false;
        Assert.False(Down());
        Assert.False(Next());

        // That window closes with it. The press stays what it was.
        _isOurs = true;
        Assert.False(Down());
        Assert.False(Up());
        NoMore();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Nobody_is_asked_while_it_is_not_watched_or_paused(bool isWatched, bool isPaused)
    {
        (_key.WatchEscape, _key.Paused) = (isWatched, isPaused);
        Assert.False(Down());
        Assert.False(Up());
        Assert.Equal(0, _asked);
        NoMore();
    }

    [Fact]
    public void No_other_key_is_ever_kept()
    {
        for (ushort key = 1; key < 255; key++)
        {
            if (key != Escape)
            {
                Assert.False(_key.Feed(key, down: true, extended: false, injected: false));
                Assert.False(_key.Feed(key, down: false, extended: false, injected: false));
            }
        }

        // Nor an Esc of another program, which the student did not press.
        Assert.False(_key.Feed(Escape, down: true, extended: false, injected: true));
        Assert.False(_key.Feed(Escape, down: false, extended: false, injected: true));
        Assert.Equal(0, _asked);
        NoMore();
    }

    /// <summary>Such as Ctrl, Shift and Esc for the Task Manager.</summary>
    [Theory]
    [InlineData(Ctrl)]
    [InlineData(Alt)]
    [InlineData(Win)]
    public void A_shortcut_of_Windows_with_Escape_goes_on(ushort with)
    {
        _reallyDown.Add(with);
        Assert.False(Down());
        Assert.False(Up());
        Assert.False(Next());
        Assert.Equal(0, _asked);
    }

    /// <summary>As when the lock screen takes over while the key is down.</summary>
    [Fact]
    public void After_a_missed_release_the_next_press_is_a_new_one()
    {
        Assert.True(Down());
        Assert.True(Next());
        _isOurs = false;
        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.False(Down());
        Assert.False(Next());
        Assert.False(Up());
    }

    /// <summary>As when one Hindi word is taken back, and the text before it is to stay.</summary>
    [Fact]
    public void A_press_for_a_word_that_is_put_together_goes_on_and_nobody_hears_of_it()
    {
        var composes = true;
        _key.LeavesEscape = () => composes;
        Assert.False(Down());

        // That ends the word, while the key is still held.
        composes = false;
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(Down());
        Assert.False(Up());
        Assert.Equal(0, _asked);
        NoMore();

        Assert.True(Down());
        Assert.True(Next());
        Assert.True(Up());
    }

    [Fact]
    public void When_nobody_can_say_whose_it_is_the_press_goes_on()
    {
        _key.KeepsEscape = () => throw new InvalidOperationException("The window is gone.");
        Assert.False(Down());
        Assert.False(Next());
        Assert.False(Up());
    }

    private bool Down() => _key.Feed(Escape, down: true, extended: false, injected: false);

    private bool Up() => _key.Feed(Escape, down: false, extended: false, injected: false);

    private bool Next() => _presses.TryTake(out var isKept, 5000) ? isKept : throw new TimeoutException("No event came.");

    private void NoMore() => Assert.False(_presses.TryTake(out _, 50));
}
