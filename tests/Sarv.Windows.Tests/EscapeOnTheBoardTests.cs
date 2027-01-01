using Sarv.Core.Geometry;
using Sarv.Core.Teaching;
using Sarv.Fakes;
using Sarv.Windows.Keys;

namespace Sarv.Windows.Tests;

/// <summary>The key as Windows tells of it, and the teacher who acts on it. Keys are fed in; no test presses a real one.</summary>
public sealed class EscapeOnTheBoardTests : IAsyncDisposable
{
    private const ushort Escape = 0x1B;

    private readonly ManualTime _time = new();
    private readonly TalkKey _key;
    private readonly FakeBoardStage _board;
    private readonly Teacher _teacher;

    public EscapeOnTheBoardTests()
    {
        _key = new(_time, watchKeyboard: false, _ => false);
        _board = new(_time);
        _teacher = new(new(
            _key, new FakeMicrophone(_time), new FakeRecognizer(_time), new FakeScreenReader(), new FakeElementFinder(), new FakeSpeaker(_time),
            new FakeDrawingStage(_time), _board, new FakeTutor(_time), new FakeSettings(), _time));
    }

    public async ValueTask DisposeAsync()
    {
        await _teacher.DisposeAsync();
        _key.Dispose();
    }

    [Fact]
    public async Task A_word_that_is_put_together_gets_its_Escape_and_the_text_gets_the_next()
    {
        await _board.OpenAsync(FakeScreenReader.DefaultMonitor, null, TestContext.Current.CancellationToken);
        await UntilAsync(() => _key.WatchEscape);
        (_board.HasTextBox, _board.IsComposing) = (true, true);
        Assert.False(Press());
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.True(_board.HasTextBox);
        Assert.True(_board.IsOpen);

        _board.IsComposing = false;
        Assert.True(Press());
        await UntilAsync(() => !_board.HasTextBox);
        Assert.True(_board.IsOpen);
        Assert.True(Press());
        await UntilAsync(() => !_board.IsOpen);
    }

    /// <returns>Whether it was kept from the text box.</returns>
    private bool Press()
    {
        var isKept = _key.Feed(Escape, down: true, extended: false, injected: false);
        Assert.Equal(isKept, _key.Feed(Escape, down: false, extended: false, injected: false));
        return isKept;
    }

    private static async Task UntilAsync(Func<bool> happens)
    {
        for (var i = 0; i < 500; i++)
        {
            if (happens())
            {
                return;
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Fail("It did not happen within 5 s.");
    }
}
