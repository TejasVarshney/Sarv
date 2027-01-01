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
}
