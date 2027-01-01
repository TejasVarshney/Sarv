using Sarv.Core.Geometry;
using Sarv.Core.Seeing;

namespace Sarv.Windows.Seeing;

internal sealed record ListedWindow(long Id, RectD Bounds)
{
    public bool IsMinimised { get; init; }

    public bool IsOurs { get; init; }

    /// <summary>Pictures of the screen show what is below it. Asked for our own windows only.</summary>
    public bool IsLeftOutOfPictures { get; init; }

    /// <summary>Nothing below it can be seen in a picture of the screen. Asked for our own windows only.</summary>
    public bool HidesBelow { get; init; }

    /// <summary>Clicks go through it, as with the overlays of games and recorders. The student sees what is below.</summary>
    public bool IsClickThrough { get; init; }

    /// <summary>Hidden by Windows itself, as on another virtual desktop.</summary>
    public bool IsCloaked { get; init; }
}

/// <summary>What the student can see of each window.</summary>
internal sealed class WindowOrder
{
    private readonly IReadOnlyList<ListedWindow> _all;
    private readonly List<ListedWindow> _shown;

    /// <param name="topFirst">All windows, the topmost first.</param>
    public WindowOrder(IReadOnlyList<ListedWindow> topFirst)
    {
        _all = topFirst;
        var counted = topFirst.Where(w => w is { IsOurs: false, IsClickThrough: false, IsCloaked: false }).ToList();
        All = [.. counted.Select(w => new WindowPlace(w.Id, w.Bounds, w.IsMinimised))];
        _shown = [.. counted.Where(w => !w.IsMinimised)];
        Ours = [.. topFirst.Where(w => w is { IsOurs: true, IsLeftOutOfPictures: false, IsClickThrough: false, IsCloaked: false, IsMinimised: false }).Select(w => w.Bounds)];
    }

    public IReadOnlyList<WindowPlace> All { get; }

    /// <summary>What our own windows cover in a picture of the screen, without the drawings.</summary>
    public IReadOnlyList<RectD> Ours { get; }

    /// <summary>Whether one of our own windows lies over all of this area of the window.</summary>
    public bool IsUnderOurs(long id, RectD area) => _all.TakeWhile(w => w.Id != id).Any(w =>
        w is { IsOurs: true, HidesBelow: true, IsClickThrough: false, IsCloaked: false, IsMinimised: false } && w.Bounds.Intersect(area) == area);

    /// <summary>Whether the student sees a window of another program over any part of this area of the window.</summary>
    public bool HasOthersOver(long id, RectD area) => _all.TakeWhile(w => w.Id != id).Any(w =>
        w is { IsOurs: false, IsClickThrough: false, IsCloaked: false, IsMinimised: false } && w.Bounds.Intersect(area) is { Width: > 0, Height: > 0 });

    public long? WindowAt(Pt point) => _shown.Find(w => w.Bounds.Contains(point))?.Id;

    /// <summary>How much of the area this window shows, from 0 to 1. Something as thin as an underline counts as 1 pixel.</summary>
    public double VisibleShare(long id, RectD area)
    {
        area = area with { Width = Math.Max(area.Width, 1), Height = Math.Max(area.Height, 1) };
        var index = _shown.FindIndex(w => w.Id == id);
        if (index < 0)
        {
            return 0;
        }

        // Cut the area along every edge. Each piece is then either covered or not.
        var seen = _shown[index].Bounds.Intersect(area);
        var above = _shown.Take(index).Select(w => w.Bounds.Intersect(seen)).Where(r => r is { Width: > 0, Height: > 0 }).ToList();
        var xs = above.SelectMany(r => new[] { r.X, r.Right }).Append(seen.X).Append(seen.Right).Distinct().Order().ToList();
        var ys = above.SelectMany(r => new[] { r.Y, r.Bottom }).Append(seen.Y).Append(seen.Bottom).Distinct().Order().ToList();
        double visible = 0;
        foreach (var (left, right) in xs.Zip(xs.Skip(1)))
        {
            foreach (var (top, bottom) in ys.Zip(ys.Skip(1)))
            {
                visible += above.Exists(r => r.Contains(new(left, top))) ? 0 : (right - left) * (bottom - top);
            }
        }

        return visible / (area.Width * area.Height);
    }
}
