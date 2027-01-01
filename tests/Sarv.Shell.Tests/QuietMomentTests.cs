using Sarv.Fakes;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class QuietMomentTests
{
    private readonly ManualTime _time = new();
    private volatile bool _isBusy;

    [Fact]
    public async Task It_comes_five_seconds_later_and_never_while_something_goes_on()
    {
        var moment = QuietMoment.ComesAsync(() => _isBusy, _time);
        _time.Advance(TimeSpan.FromSeconds(4.9));
        await Task.Delay(30, TestContext.Current.CancellationToken);
        Assert.False(moment.IsCompleted);

        _isBusy = true;
        _time.Advance(TimeSpan.FromSeconds(0.2));
        await Task.Delay(30, TestContext.Current.CancellationToken);
        Assert.False(moment.IsCompleted);

        // Who just got an answer often asks again at once.
        _isBusy = false;
        await Task.Delay(30, TestContext.Current.CancellationToken);
        Assert.False(moment.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(5));
        await moment.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    /// <summary>The export of a board is mostly asked for while the teacher still talks. That it failed must not get lost.</summary>
    [Fact]
    public async Task A_message_during_an_answer_waits_for_its_end_and_loses_nothing()
    {
        var said = new List<IslandNotice>();
        var notices = new QuietNotices(() => _isBusy, said.Add, _time);
        _isBusy = true;
        var saying = notices.SayAsync(new("Exported", CanShowFile: true));
        _time.Advance(TimeSpan.FromSeconds(30));
        await Task.Delay(30, TestContext.Current.CancellationToken);
        Assert.Empty(said);

        _isBusy = false;
        for (var i = 0; i < 100 && !saying.IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Equal([new("Exported", CanShowFile: true)], said);
    }

    [Fact]
    public async Task A_message_comes_at_once_when_nothing_goes_on()
    {
        var said = new List<IslandNotice>();
        await new QuietNotices(() => _isBusy, said.Add, _time).SayAsync(new("Not exported", CanShowFile: false));
        Assert.Equal([new("Not exported", CanShowFile: false)], said);
    }
}
