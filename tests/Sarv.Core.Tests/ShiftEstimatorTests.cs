using Sarv.Core.Tracking;
using static Sarv.Core.Tests.Tracking.TestPages;

namespace Sarv.Core.Tests.Tracking;

public class ShiftEstimatorTests
{
    private static readonly GrayFrame P = Page(1);

    [Theory]
    [InlineData(0, 37)]
    [InlineData(0, -210)]
    [InlineData(0, 780)] // 780 of 900 rows is a Page Down
    [InlineData(-12, 0)]
    [InlineData(0, 0)]
    public void Finds_the_shift(int dx, int dy)
    {
        var s = ShiftEstimator.Estimate(View(P, 100, 900), View(P, 100 + dx, 900 + dy));
        Assert.Equal(new Shift(-dx, -dy, true), s);
    }

    [Fact]
    public void Ignores_our_own_drawings() =>
        Assert.Equal(-120, ShiftEstimator.Estimate(View(P, 0, 0), WithInk(View(P, 0, 120))).Dy);

    [Fact]
    public void Ignores_a_fixed_header() =>
        Assert.Equal(-120, ShiftEstimator.Estimate(WithHeader(View(P, 0, 0)), WithHeader(View(P, 0, 120))).Dy);

    [Fact]
    public void Does_not_guess_on_repeating_rows() =>
        Assert.False(ShiftEstimator.Estimate(Rows(0), Rows(60)).Found);

    [Fact]
    public void Does_not_guess_on_a_blank_page() =>
        Assert.False(ShiftEstimator.Estimate(Blank(250), Blank(245)).Found);

    [Fact]
    public void Does_not_match_a_different_page() =>
        Assert.False(ShiftEstimator.Estimate(View(P, 0, 0), View(Page(99), 0, 0)).Found);

    [Fact]
    public void Frames_of_different_sizes_are_never_matched()
    {
        var small = new GrayFrame(new byte[100], 10, 10);
        Assert.False(ShiftEstimator.Estimate(View(P, 0, 0), small).Found);
    }
}
