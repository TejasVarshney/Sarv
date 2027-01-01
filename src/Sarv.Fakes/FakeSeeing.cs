using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;

namespace Sarv.Fakes;

public sealed class FakeScreenReader(CallLog? log = null) : IScreenReader
{
    /// <summary>Twice as large as the picture the AI gets.</summary>
    public static readonly MonitorInfo DefaultMonitor = new(@"\\.\DISPLAY1", new RectD(0, 0, 2000, 1000), 1, true);

    public MonitorInfo Monitor { get; set; } = DefaultMonitor;

    public bool IsUnavailable { get; set; }

    public static ScreenPicture PictureOf(MonitorInfo monitor)
    {
        var (width, height) = ((int)monitor.Bounds.Width / 2, (int)monitor.Bounds.Height / 2);
        return new(
            new AiImage([1, 2, 3], width, height), new PixelMap(monitor.Bounds, width, height), monitor,
            new GrayFrame([], 0, 0), [], Task.FromResult<byte[]>([4, 5, 6]));
    }

    public void Prepare() => log?.Add("screen prepare");

    public MonitorInfo PointedAt() => Monitor;

    public Task<ScreenPicture> TakeAsync(CancellationToken ct) => TakeAsync(Monitor, ct);

    public Task<ScreenPicture> TakeAsync(MonitorInfo monitor, CancellationToken ct)
    {
        log?.Add("picture");
        return IsUnavailable
            ? Task.FromException<ScreenPicture>(new ScreenUnavailableException("The screen is locked."))
            : Task.FromResult(PictureOf(monitor));
    }

    public void Dispose()
    {
    }
}

public sealed class FakeElementFinder : IElementFinder
{
    /// <summary>Names and places of what is on the screen.</summary>
    public Dictionary<string, RectD> Elements { get; } = [];

    public Task<RectD?> FindAsync(string name, RectD near, CancellationToken ct) =>
        Task.FromResult<RectD?>(Elements.TryGetValue(name, out var found) ? found : null);
}

public sealed class FakeWindowTracker : IWindowTracker
{
    private readonly object _gate = new();
    private List<WindowPlace> _windows = [];
    private volatile RectD[] _ours = [];

    public event Action? Changed;

    /// <summary>Replaces all windows, topmost first.</summary>
    public void Set(params WindowPlace[] windows)
    {
        lock (_gate)
        {
            _windows = [.. windows];
        }

        Changed?.Invoke();
    }

    /// <summary>Replaces what our own windows cover. Like the real one, it raises nothing.</summary>
    public void SetOurs(params RectD[] ours) => _ours = [.. ours];

    public IReadOnlyList<RectD> Ours() => _ours;

    public bool IsUnderOurs(long windowId, RectD area) => false;

    public IReadOnlyList<WindowPlace> All()
    {
        lock (_gate)
        {
            return [.. _windows];
        }
    }

    public long? WindowAt(Pt point) => All().FirstOrDefault(w => !w.Minimised && w.Bounds.Contains(point))?.Id;

    public WindowPlace? Where(long windowId) => All().FirstOrDefault(w => w.Id == windowId);

    /// <summary>Looks at a grid of points, which is exact enough for tests.</summary>
    public double VisibleShare(long windowId, RectD area)
    {
        const int steps = 40;
        var seen = 0;
        for (var i = 0; i < steps * steps; i++)
        {
            var point = new Pt(area.X + (area.Width * ((i % steps) + 0.5) / steps), area.Y + (area.Height * ((i / steps) + 0.5) / steps));
            seen += WindowAt(point) == windowId ? 1 : 0;
        }

        return (double)seen / (steps * steps);
    }

    public void Dispose()
    {
    }
}
