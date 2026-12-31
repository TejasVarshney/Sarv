using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Overlay;
using Sarv.Tests;
using Sarv.Windows;

namespace Sarv.Overlay.Tests;

/// <summary>Uses a real window on this screen. Clicks are messages to that window only; the mouse is not touched.</summary>
[Collection(ScreenCollection.Name)]
public class ClearButtonTests
{
    private const uint MouseMove = 0x0200, ButtonDown = 0x0201, ButtonUp = 0x0202;

    [Fact]
    public void It_shows_only_when_told()
    {
        using var button = new ClearButton(Monitors.AtPointer());
        Assert.False(IsWindowVisible(button.Handle));
        button.Show();
        Assert.True(Soon(() => IsWindowVisible(button.Handle)));
        button.Hide();
        Assert.True(Soon(() => !IsWindowVisible(button.Handle)));
    }

    [Fact]
    public void A_click_clears_every_drawing_of_every_answer()
    {
        var scene = new Scene();
        using var button = new ClearButton(Monitors.AtPointer());
        scene.Changed += () => (scene.Items.Count > 0 ? (Action)button.Show : button.Hide)();
        button.Clicked += scene.Clear;
        for (var answer = 0; answer < 3; answer++)
        {
            scene.Add(Guid.NewGuid(), new Circle(new(100, 100), 20, 20, "a", null), null);
            scene.Add(Guid.NewGuid(), new WrittenText("b", new(5, 5)), null);
        }

        Assert.True(Soon(() => IsWindowVisible(button.Handle)));
        Click(button, 10, 10);
        Assert.True(Soon(() => scene.Items.Count == 0));
        Assert.True(Soon(() => !IsWindowVisible(button.Handle)));
    }

    [Fact]
    public void Letting_go_beside_it_does_not_count()
    {
        var clicks = 0;
        using var button = new ClearButton(Monitors.AtPointer());
        button.Clicked += () => Interlocked.Increment(ref clicks);
        button.Show();
        PostMessage(button.Handle, ButtonDown, 1, At(10, 10));
        PostMessage(button.Handle, ButtonUp, 0, At(-30, 10));
        PostMessage(button.Handle, ButtonUp, 0, At(10, 10));
        Click(button, 10, 10);
        Assert.True(Soon(() => clicks > 0));
        Thread.Sleep(50);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void It_sits_at_the_top_centre_of_its_monitor_and_grows_with_scaling()
    {
        var monitor = Monitors.AtPointer();
        using var button = new ClearButton(monitor);
        // Otherwise Windows answers this program in units that ignore the scaling.
        var before = SetThreadDpiAwarenessContext(-4);
        GetWindowRect(button.Handle, out var r);
        SetThreadDpiAwarenessContext(before);
        Assert.Equal(monitor.Bounds.X + (monitor.Bounds.Width / 2), (r.Left + r.Right) / 2.0, 1.0);
        Assert.InRange(r.Top - monitor.Bounds.Y, 1, 40 * monitor.Scale);
        Assert.Equal(36 * monitor.Scale, r.Bottom - r.Top, 1.0);
    }

    /// <summary>It must not take the keyboard from the student's app, and must not be in the picture the AI gets.</summary>
    [Fact]
    public void It_never_takes_focus_and_is_never_in_a_capture()
    {
        const long topmost = 0x8, clickThrough = 0x20, noActivate = 0x08000000;
        using var button = new ClearButton(Monitors.AtPointer());
        button.Show();
        Assert.True(Soon(() => IsWindowVisible(button.Handle)));
        var style = GetWindowLongPtr(button.Handle, -20);
        Assert.Equal(topmost | noActivate, style & (topmost | clickThrough | noActivate));
        Assert.True(GetWindowDisplayAffinity(button.Handle, out var affinity));
        Assert.Equal(0x11u, affinity); // left out of captures
        Assert.NotEqual(button.Handle, GetForegroundWindow());
    }

    [Fact]
    public void Windows_sends_a_click_there_to_the_button_even_under_the_drawing_window()
    {
        var before = SetThreadDpiAwarenessContext(-4);
        try
        {
            var monitor = Monitors.AtPointer();
            using var button = new ClearButton(monitor);
            using var overlay = new OverlayWindow(monitor);
            button.Show();
            Assert.True(Soon(() => IsWindowVisible(button.Handle)));
            overlay.Render(_ => { });
            overlay.Show();
            GetWindowRect(button.Handle, out var r);
            var middle = new Point { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
            Assert.Equal(button.Handle, WindowFromPoint(middle));
        }
        finally
        {
            SetThreadDpiAwarenessContext(before);
        }
    }

    private static void Click(ClearButton button, int x, int y)
    {
        PostMessage(button.Handle, MouseMove, 0, At(x, y));
        PostMessage(button.Handle, ButtonDown, 1, At(x, y));
        PostMessage(button.Handle, ButtonUp, 0, At(x, y));
    }

    private static nint At(int x, int y) => (y << 16) | (x & 0xFFFF);

    private static bool Soon(Func<bool> done) => SpinWait.SpinUntil(done, TimeSpan.FromSeconds(5));

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint window, uint message, nint w, nint l);

    [DllImport("user32.dll")]
    private static extern nint SetThreadDpiAwarenessContext(nint context);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll")]
    private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
}
