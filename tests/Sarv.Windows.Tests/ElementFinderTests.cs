using System.Diagnostics;
using Sarv.Core.Geometry;
using Sarv.Tests;
using Sarv.Windows.Seeing;

namespace Sarv.Windows.Tests;

/// <summary>With a small window of our own on the real screen.</summary>
[Collection(ScreenCollection.Name)]
public sealed class ElementFinderTests : IDisposable
{
    private static readonly RectD Place = new(300, 300, 400, 300);

    private readonly TestWindows _windows = new();
    private readonly WindowTracker _tracker = new(ourProcess: 0);
    private readonly ElementFinder _finder;
    private readonly long _window;

    public ElementFinderTests()
    {
        _finder = new ElementFinder(_tracker);
        _window = _windows.Open(Place);
        _windows.Add(_window, "Button", "&Save", new(20, 30, 80, 25));
        _windows.Add(_window, "Button", "Save As…", new(20, 80, 80, 25));
        _windows.Add(_window, "Button", "Save", new(300, 250, 80, 25));
        _windows.PutOnTop(_window);
    }

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _tracker.Dispose();
        _windows.Dispose();
    }

    [Fact]
    public async Task The_nearest_button_with_that_name_is_found()
    {
        // The window has a border of 1 px.
        await Warm();
        Assert.Equal(new RectD(321, 331, 80, 25), await _finder.FindAsync("Save button", new(330, 340, 10, 10), Stop));
        Assert.Equal(new RectD(601, 551, 80, 25), await _finder.FindAsync("save", new(600, 540, 10, 10), Stop));
        Assert.Equal(new RectD(321, 381, 80, 25), await _finder.FindAsync("Save as", new(330, 340, 10, 10), Stop));
        Assert.Null(await _finder.FindAsync("Print", new(330, 340, 10, 10), Stop));
    }

    [Fact]
    public async Task A_program_that_hangs_holds_nothing_up()
    {
        await Warm();
        using (_windows.Hang())
        {
            for (var i = 0; i < 3; i++)
            {
                var clock = Stopwatch.StartNew();
                Assert.Null(await _finder.FindAsync("Save", new(330, 340, 10, 10), Stop));
                Assert.True(clock.ElapsedMilliseconds < 250, $"{clock.ElapsedMilliseconds} ms");
            }
        }

        // It works again once the program answers.
        var until = Stopwatch.StartNew();
        RectD? found = null;
        while (found is null && until.Elapsed < TimeSpan.FromSeconds(5))
        {
            await Task.Delay(50, Stop);
            found = await _finder.FindAsync("Save", new(330, 340, 10, 10), Stop);
        }

        Assert.NotNull(found);
    }

    /// <summary>The very first search in a program loads Windows' part for it, which can take longer than a search may.</summary>
    private async Task Warm()
    {
        for (var i = 0; i < 50 && await _finder.FindAsync("Save", new(330, 340, 10, 10), Stop) is null; i++)
        {
            await Task.Delay(50, Stop);
        }
    }
}
