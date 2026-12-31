using Sarv.Core.Geometry;

namespace Sarv.Overlay.Tests;

/// <summary>Takes the place of an overlay window and remembers what it was told to draw.</summary>
internal sealed class StandInCanvas(MonitorInfo monitor) : IStageCanvas
{
    private readonly object _gate = new();
    private readonly List<IReadOnlyList<InkedItem>> _frames = [];

    public event Action? MonitorChanged;

    public MonitorInfo Monitor { get; } = monitor;

    /// <summary>What is on the screen now.</summary>
    public IReadOnlyList<InkedItem> Shown => Frames is [.., var last] ? last : [];

    public IReadOnlyList<IReadOnlyList<InkedItem>> Frames
    {
        get
        {
            lock (_gate)
            {
                return [.. _frames];
            }
        }
    }

    public bool IsVisible { get; private set; }

    public bool IsExcluded { get; private set; }

    public bool IsDisposed { get; private set; }

    public HashSet<Guid> Forgotten { get; } = [];

    /// <summary>Set to make drawing fail until it is null again.</summary>
    public Exception? Fail { get; set; }

    public void Render(IReadOnlyList<InkedItem> items)
    {
        if (Fail is { } failure)
        {
            throw failure;
        }

        lock (_gate)
        {
            _frames.Add(items);
        }

        // A real one waits for the screen's next refresh.
        Thread.Sleep(1);
    }

    public void Forget(IReadOnlyList<Guid> gone) => Forgotten.UnionWith(gone);

    public void Show() => IsVisible = true;

    public void Hide() => IsVisible = false;

    public void SetExcludedFromCapture(bool excluded) => IsExcluded = excluded;

    public void ChangeMonitor() => MonitorChanged?.Invoke();

    public void Dispose() => IsDisposed = true;
}
