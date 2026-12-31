using Sarv.Tests;

namespace Sarv.Windows.Tests;

/// <summary>These use the real screen of the PC running the tests. Pictures stay in memory.</summary>
[Collection(ScreenCollection.Name)]
public class RealScreenTests
{
    [Fact]
    public void Every_monitor_has_a_graphics_card()
    {
        foreach (var monitor in Monitors.All())
        {
            using var device = MonitorGraphics.CreateDevice(monitor.DeviceName);
            Assert.NotNull(device);
        }
    }

    [Fact]
    public void The_real_screen_is_captured_at_its_full_size()
    {
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        var frame = capture.Capture(monitor);
        Assert.Equal((monitor.Bounds.Width, monitor.Bounds.Height), (frame.Width, frame.Height));
        Assert.True(frame.Bgra.Distinct().Count() > 1, "the picture is one flat colour");
    }
}
