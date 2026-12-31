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
    private readonly Stack<ShiftEstimator.Detail> _spare = [];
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

    /// <param name="current">It is copied, so the caller can use its memory again.</param>
    public FollowState Update(GrayFrame current)
    {
        ShiftEstimator.Detail now;
        if (_spare.TryPop(out var spare) && (spare.Width, spare.Height) == (current.Width, current.Height))
        {
            (now = spare).Read(current);
        }
        else
        {
            now = new(current);
        }

        // A picture of a page takes megabytes, and there can be over a hundred in a second.
        ShiftEstimator.Detail?[] held = [now, _reference?.Page, _last?.Page];
        var state = Find(now);
        foreach (var page in held.Distinct())
        {
            if (page is not null && page != _first.Page && page != _reference?.Page && page != _last?.Page)
            {
                _spare.Push(page);
            }
        }

        return state;
    }

    private FollowState Find(ShiftEstimator.Detail now)
    {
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
        var halfGone = Math.Abs(shift.Dy) > now.Height / 2 || Math.Abs(shift.Dx) > now.Width / 2;
        _reference = halfGone ? _last : from;

        if (WhereTheSpotWent(now, page) is not { } offset)
        {
            return State = FollowState.Lost;
        }

        Offset = offset;
        var place = _drawing with { X = _drawing.X + Offset.X, Y = _drawing.Y + Offset.Y };
        var visible = place.Intersect(new(0, 0, now.Width, now.Height));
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
