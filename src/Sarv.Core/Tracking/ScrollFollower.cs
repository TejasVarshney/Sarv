using Sarv.Core.Geometry;

namespace Sarv.Core.Tracking;

public enum FollowState
{
    Following,

    /// <summary>The place is known, but scrolled out of sight.</summary>
    OffScreen,

    /// <summary>The place cannot be found. It may come back.</summary>
    Lost,
}

/// <summary>Keeps track of where a drawing's place on a page is while the page scrolls.</summary>
/// <param name="first">The page when the drawing was made.</param>
/// <param name="drawing">The drawing's place in that picture.</param>
public sealed class ScrollFollower(GrayFrame first, RectD drawing)
{
    private readonly Seen _first = new(new(first), default);
    private Seen? _reference;
    private Seen? _last;

    /// <summary>How far the place moved since the start. Keeps its last value while lost.</summary>
    public Pt Offset { get; private set; }

    public FollowState State { get; private set; } = FollowState.Following;

    public FollowState Update(GrayFrame current)
    {
        var now = new ShiftEstimator.Detail(current);

        // The reference changes rarely, so that small errors cannot add up. After a big jump it may share nothing
        // with the page now, while the last picture seen still does. The first picture helps after getting lost.
        var from = _reference ?? _first;
        var shift = ShiftEstimator.Estimate(from.Page, now);
        foreach (var other in new[] { _last, _first })
        {
            if (!shift.Found && other is not null && other != from)
            {
                from = other;
                shift = ShiftEstimator.Estimate(from.Page, now);
            }
        }

        if (!shift.Found)
        {
            return State = FollowState.Lost;
        }

        Offset = new(from.Offset.X + shift.Dx, from.Offset.Y + shift.Dy);
        _last = new(now, Offset);
        var halfGone = Math.Abs(shift.Dy) > current.Height / 2 || Math.Abs(shift.Dx) > current.Width / 2;
        _reference = halfGone ? _last : from;

        var place = drawing with { X = drawing.X + Offset.X, Y = drawing.Y + Offset.Y };
        var visible = place.Intersect(new(0, 0, current.Width, current.Height));
        return State = visible.Width > 0 ? FollowState.Following : FollowState.OffScreen;
    }

    private sealed record Seen(ShiftEstimator.Detail Page, Pt Offset);
}
