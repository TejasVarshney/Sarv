using System.Collections.Concurrent;
using Sarv.Core.Listening;
using Sarv.Windows.Keys;

namespace Sarv.Windows.Tests;

/// <summary>Keys are fed in; no test presses a real one.</summary>
public class TalkKeyTests
{
    [Fact]
    public void Events_come_in_order_and_never_on_the_thread_that_watches_the_keyboard()
    {
        using var key = new TalkKey(TimeProvider.System, watchKeyboard: false, _ => true);
        using var got = new BlockingCollection<(TalkKeyEvent Event, int Thread)>();
        key.Happened += e => got.Add((e, Environment.CurrentManagedThreadId));
        key.Feed(0xA2, down: true, extended: false, injected: false);
        key.Feed(0xA4, down: true, extended: false, injected: false);
        var events = Enumerable.Range(0, 2).Select(_ => Next(got)).ToList();
        key.Feed(0xA4, down: false, extended: false, injected: false);
        events.Add(Next(got));
        Assert.Equal([TalkKeyEvent.Pressed, TalkKeyEvent.Started, TalkKeyEvent.Released], events.Select(e => e.Event));
        Assert.DoesNotContain(events, e => e.Thread == Environment.CurrentManagedThreadId);
    }

    [Fact]
    public void Changing_the_shortcut_from_inside_an_event_does_not_hang()
    {
        using var key = new TalkKey(TimeProvider.System, watchKeyboard: false, _ => true);
        using var got = new BlockingCollection<(TalkKeyEvent Event, int Thread)>();
        key.Happened += e =>
        {
            // As a window does that hands the event to its own thread and waits, while that thread saves settings.
            Task.Run(() => key.Shortcut = TalkShortcut.CtrlWin).Wait(2000);
            got.Add((e, 0));
        };
        key.Feed(0xA2, down: true, extended: false, injected: false);
        key.Feed(0xA4, down: true, extended: false, injected: false);
        Assert.Equal(TalkKeyEvent.Pressed, Next(got).Event);
        Assert.Equal(TalkKeyEvent.Cancelled, Next(got).Event);
    }

    [Fact]
    public void The_keyboard_can_be_watched_and_let_go()
    {
        var key = new TalkKey();
        key.Dispose();
        key.Dispose();
    }

    /// <summary>Windows holds up every key of every program until the hook returns.</summary>
    [Fact]
    public void The_keyboard_waits_less_than_a_millisecond_for_us()
    {
        using var key = new TalkKey(TimeProvider.System, watchKeyboard: false, _ => true);
        for (var i = 0; i < 4000; i++)
        {
            key.Feed((ushort)(0x41 + (i / 2 % 26)), down: i % 2 == 0, extended: false, injected: false);
            if (i % 200 == 0)
            {
                Thread.Sleep(5);
            }
        }

        var delays = key.Delays.Order().ToList();
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{delays.Count} keys: 99% within {delays[(int)(delays.Count * 0.99)].TotalMicroseconds} µs, longest {delays[^1].TotalMicroseconds}");
        Assert.Equal(4000, delays.Count);
        Assert.True(delays[(int)(delays.Count * 0.99)] < TimeSpan.FromMilliseconds(1));
    }

    private static (TalkKeyEvent Event, int Thread) Next(BlockingCollection<(TalkKeyEvent, int)> got) =>
        got.TryTake(out var next, 5000) ? next : throw new TimeoutException("No event came.");
}
