using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;
using Sarv.Windows;

namespace Sarv.Overlay.Tests;

/// <summary>A made-up screen: windows with pages in them, seen through frame sources like the real one.</summary>
internal sealed class StandInScreen(TimeProvider time)
{
    private const byte Desk = 128;

    /// <summary>The brightness of #FF3B6B.</summary>
    private const byte OurInk = 123;
    private readonly object _gate = new();
    private readonly Dictionary<string, (CapturedFrame Frame, GrayFrame Grey)> _shown = [];
    private readonly List<Source> _open = [];

    /// <summary>How many sources were ever opened.</summary>
    public int Opened { get; private set; }

    public int Reads { get; private set; }

    public bool CannotOpen { get; set; }

    /// <summary>The name of a monitor that cannot be read while others can.</summary>
    public string? CannotOpenOn { get; set; }

    public int OpenNow
    {
        get
        {
            lock (_gate)
            {
                return _open.Count;
            }
        }
    }

    /// <summary>Paints the windows on a monitor, topmost first, each with what it shows from its top left corner.</summary>
    /// <param name="ink">Something of ours on top of everything.</param>
    /// <param name="opacity">How much of the page the ink hides.</param>
    public void Show(MonitorInfo monitor, IReadOnlyList<(RectD Bounds, GrayFrame Page)> windows, IEnumerable<RectD>? ink = null, double opacity = 1)
    {
        var (width, height) = ((int)monitor.Bounds.Width, (int)monitor.Bounds.Height);
        var grey = new byte[width * height];
        Array.Fill(grey, Desk);
        foreach (var (bounds, page) in windows.Reverse())
        {
            var (left, top) = ((int)(bounds.X - monitor.Bounds.X), (int)(bounds.Y - monitor.Bounds.Y));
            for (var y = Math.Max(0, -top); y < Math.Min(Math.Min(page.Height, (int)bounds.Height), height - top); y++)
            {
                for (var x = Math.Max(0, -left); x < Math.Min(Math.Min(page.Width, (int)bounds.Width), width - left); x++)
                {
                    grey[((y + top) * width) + x + left] = page.Pixels[(y * page.Width) + x];
                }
            }
        }

        foreach (var bit in ink ?? [])
        {
            var on = bit.Intersect(monitor.Bounds);
            for (var y = (int)(on.Y - monitor.Bounds.Y); y < on.Bottom - monitor.Bounds.Y && y < height; y++)
            {
                for (var x = (int)(on.X - monitor.Bounds.X); x < on.Right - monitor.Bounds.X && x < width; x++)
                {
                    grey[(y * width) + x] = (byte)((OurInk * opacity) + (grey[(y * width) + x] * (1 - opacity)));
                }
            }
        }

        var bgra = new byte[grey.Length * 4];
        for (var i = 0; i < grey.Length; i++)
        {
            bgra[i * 4] = bgra[(i * 4) + 1] = bgra[(i * 4) + 2] = grey[i];
        }

        lock (_gate)
        {
            _shown[monitor.DeviceName] = (new(bgra, width, height, width * 4, monitor) { ComposedAt = time.GetElapsedTime(0) }, new(grey, width, height));
        }
    }

    public GrayFrame Grey(MonitorInfo monitor)
    {
        lock (_gate)
        {
            return _shown[monitor.DeviceName].Grey;
        }
    }

    public IFrameSource Open(MonitorInfo monitor)
    {
        lock (_gate)
        {
            if (CannotOpen || CannotOpenOn == monitor.DeviceName)
            {
                throw new ScreenUnavailableException("The screen is locked.");
            }

            Opened++;
            _open.Add(new(this, monitor.DeviceName));
            return _open[^1];
        }
    }

    /// <summary>As after sleep or a display change.</summary>
    public void CutOff()
    {
        lock (_gate)
        {
            _open.ForEach(s => s.IsLost = true);
        }
    }

    private sealed class Source(StandInScreen screen, string monitor) : IFrameSource
    {
        private CapturedFrame? _last;

        public bool IsLost { get; set; }

        public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
        {
            frame = null;
            lock (screen._gate)
            {
                screen.Reads++;
                if (IsLost)
                {
                    return FrameStatus.AccessLost;
                }

                if (screen._shown.TryGetValue(monitor, out var shown) && shown.Frame != _last)
                {
                    frame = _last = shown.Frame;
                    return FrameStatus.Ok;
                }
            }

            Thread.Sleep(timeout < TimeSpan.FromMilliseconds(3) ? timeout : TimeSpan.FromMilliseconds(3));
            return FrameStatus.NoChange;
        }

        public void Dispose()
        {
            lock (screen._gate)
            {
                screen._open.Remove(this);
            }
        }
    }
}
