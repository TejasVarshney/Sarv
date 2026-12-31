using Sarv.Core.Geometry;
using Sarv.Core.Tracking;
using static Sarv.Core.Tests.Tracking.TestPages;

namespace Sarv.Core.Tests.Tracking;

/// <summary>A drawing that has lost its place must fade. It must never sit on something else as if that were right.</summary>
public class WrongPlaceTests
{
    private const int Width = 440;
    private const int Height = 1100;
    private const int RowHeight = 20;

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(10, true)]
    [InlineData(25, true)]
    [InlineData(1, false)]
    [InlineData(3, false)]
    [InlineData(10, false)]
    [InlineData(25, false)]
    public void Similar_rows_scrolled_by_whole_rows(int rows, bool numbered)
    {
        foreach (var header in new[] { 0, 2, 8 })
        {
            var f = new ScrollFollower(Sheet(0, numbered, header), new RectD(150, 500, 120, 20));
            var state = f.Update(Sheet(rows, numbered, header));
            Assert.True(state == FollowState.Lost || f.Offset == new Pt(0, -rows * RowHeight), $"{state} at {f.Offset} with a header of {header} rows");
        }
    }

    [Fact]
    public void Something_typed_into_a_sheet_does_not_lose_the_place()
    {
        var before = Sheet(0, numbered: true, header: 2);
        var after = Copy(before);
        Word(after, 30, 300, 42);
        var f = new ScrollFollower(before, new RectD(150, 500, 120, 20));
        Assert.Equal((FollowState.Following, new Pt(0, 0)), (f.Update(after), f.Offset));
    }

    [Theory]
    [InlineData(80)]
    [InlineData(150)]
    [InlineData(250)]
    public void A_drawing_on_a_fixed_toolbar_stays_there(int toolbar)
    {
        for (var seed = 1; seed <= 10; seed++)
        {
            var (page, bar) = (Page(seed), Page(seed + 100));
            GrayFrame Screen(int y) => Stack(View(bar, 0, 0, Width, toolbar), View(page, 0, y, Width, Height - toolbar));
            var f = new ScrollFollower(Screen(0), new RectD(180, 20, 100, 40));
            foreach (var y in new[] { 37, 200, 450, 1200, 0 })
            {
                Assert.NotEqual(FollowState.OffScreen, f.Update(Screen(y)));
                Assert.Equal(new Pt(0, 0), f.Offset);
            }

            Assert.Equal(FollowState.Following, f.State);
        }
    }

    [Theory]
    [InlineData(0.4)]
    [InlineData(0.6)]
    [InlineData(0.7)]
    [InlineData(0.8)]
    public void A_drawing_in_a_scrolling_pane_beside_a_still_one(double still)
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var (top, bottom) = (Page(seed), Page(seed + 100));
            var split = (int)(Height * (1 - still));
            GrayFrame Screen(int y) => Stack(View(top, 0, y, Width, split), View(bottom, 0, 0, Width, Height - split));
            var f = new ScrollFollower(Screen(0), new RectD(180, 90, 120, 60));
            f.Update(Screen(43));
            Assert.True(f.State == FollowState.Lost || f.Offset == new Pt(0, -43), $"seed {seed}: {f.State} at {f.Offset}");
        }
    }

    /// <summary>As when the pointer rests on a button that was just marked.</summary>
    [Fact]
    public void A_highlight_on_the_marked_thing_does_not_lose_it()
    {
        var page = Page(1);
        var spot = new RectD(100, 300, 200, 100);
        var f = new ScrollFollower(View(page, 0, 0), spot);
        foreach (var y in new[] { 0, 1, 40, 300 })
        {
            var now = View(page, 0, y);
            for (var row = Math.Max(0, 300 - y); row < 400 - y; row++)
            {
                for (var x = 100; x < 300; x++)
                {
                    now.Pixels[(row * now.Width) + x] = (byte)(now.Pixels[(row * now.Width) + x] * 0.8);
                }
            }

            Assert.Equal((FollowState.Following, new Pt(0, -y)), (f.Update(now), f.Offset));
        }
    }

    /// <summary>A grid of cells that nearly all say the same. The header rows stay when it scrolls.</summary>
    private static GrayFrame Sheet(int firstRow, bool numbered, int header)
    {
        var frame = new GrayFrame(new byte[Width * Height], Width, Height);
        Array.Fill(frame.Pixels, (byte)255);
        for (var line = 0; line < Height / RowHeight; line++)
        {
            var row = line < header ? line - 1000 : line + firstRow;
            var y = line * RowHeight;
            for (var x = 0; x < Width; x++)
            {
                frame.Pixels[(y * Width) + x] = 200;
            }

            for (var column = 0; column < Width; column += 80)
            {
                for (var i = 0; i < RowHeight; i++)
                {
                    frame.Pixels[((y + i) * Width) + column] = 200;
                }

                Word(frame, column + 30, y, line < header ? 500 + line + column : 42);
            }

            if (numbered || row % 20 == 7)
            {
                Word(frame, 5, y, 1000 + row);
            }
        }

        return frame;
    }

    /// <summary>A small pattern of dark strokes, the same for the same number.</summary>
    private static void Word(GrayFrame frame, int left, int top, int which)
    {
        var random = new Random(which);
        for (var y = 5; y < 15; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                if (random.Next(100) < 35)
                {
                    frame.Pixels[((top + y) * frame.Width) + left + x] = 30;
                }
            }
        }
    }

    private static GrayFrame Copy(GrayFrame frame) => frame with { Pixels = [.. frame.Pixels] };

    private static GrayFrame Stack(GrayFrame above, GrayFrame below) =>
        new([.. above.Pixels, .. below.Pixels], above.Width, above.Height + below.Height);
}
