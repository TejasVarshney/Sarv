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

/// <summary>
/// Keeps track of where a drawing's place is while the page scrolls. The place can also be on something that
/// stays while the rest scrolls. When the two cannot be told apart, the place counts as lost.
/// </summary>
/// <param name="first">The page when the drawing was made.</param>
/// <param name="drawing">The drawing's place in that picture.</param>
public sealed class ScrollFollower
{
    private const double MinLikeness = 0.5;
    private const double MinLikenessToStay = 0.7;
    private const double MinLead = 0.1;

    private readonly RectD _drawing;
    private readonly Seen _first;
    private readonly Spot _spot;
    private Seen? _reference;
    private Seen? _last;

    public ScrollFollower(GrayFrame first, RectD drawing)
    {
        _drawing = drawing;
        _first = new(new(first), default);
        _spot = new(_first.Page, drawing);
    }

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

        var page = new Pt(from.Offset.X + shift.Dx, from.Offset.Y + shift.Dy);
        _last = new(now, page);
        var halfGone = Math.Abs(shift.Dy) > current.Height / 2 || Math.Abs(shift.Dx) > current.Width / 2;
        _reference = halfGone ? _last : from;

        if (WhereTheSpotWent(now, page) is not { } offset)
        {
            return State = FollowState.Lost;
        }

        Offset = offset;
        var place = _drawing with { X = _drawing.X + Offset.X, Y = _drawing.Y + Offset.Y };
        var visible = place.Intersect(new(0, 0, current.Width, current.Height));
        return State = visible.Width > 0 ? FollowState.Following : FollowState.OffScreen;
    }

    /// <summary>With the page, or nowhere, or null when that is not clear.</summary>
    private Pt? WhereTheSpotWent(ShiftEstimator.Detail now, Pt page)
    {
        var moved = _spot.LikenessAt(now, page);
        if (page == Offset)
        {
            return moved < MinLikeness ? null : page;
        }

        var stayed = _spot.LikenessAt(now, Offset);
        if (stayed >= MinLikenessToStay && stayed - (moved ?? 0) >= MinLead)
        {
            return Offset;
        }

        // Out of sight, or on a blank part, there is only the page to go by.
        return moved is null || (moved >= MinLikeness && moved - (stayed ?? 0) >= MinLead) ? page : null;
    }

    private sealed record Seen(ShiftEstimator.Detail Page, Pt Offset);
}
