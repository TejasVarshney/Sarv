using Sarv.Core.Geometry;

namespace Sarv.Core.Tests;

public class RectDTests
{
    [Fact]
    public void Intersect_of_separate_rects_is_empty()
    {
        var r = new RectD(0, 0, 10, 10).Intersect(new RectD(20, 20, 5, 5));
        Assert.Equal(0, r.Width);
        Assert.Equal(0, r.Height);
    }

    [Fact]
    public void Contains_works_with_negative_origin() =>
        Assert.True(new RectD(-1920, 0, 1920, 1080).Contains(new Pt(-5, 100)));
}
