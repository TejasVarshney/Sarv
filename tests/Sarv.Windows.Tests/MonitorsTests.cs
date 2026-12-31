using Sarv.Core.Geometry;

namespace Sarv.Windows.Tests;

/// <summary>These read the real display settings of the PC running the tests.</summary>
public class MonitorsTests
{
    [Fact]
    public void Exactly_one_monitor_is_primary_and_it_starts_at_the_origin()
    {
        var primary = Assert.Single(Monitors.All(), m => m.IsPrimary);
        Assert.Equal(new Pt(0, 0), new Pt(primary.Bounds.X, primary.Bounds.Y));
        Assert.InRange(primary.Scale, 1.0, 5.0);
    }

    [Fact]
    public void The_monitor_at_the_pointer_is_one_of_the_monitors() =>
        Assert.Contains(Monitors.AtPointer(), Monitors.All());
}
