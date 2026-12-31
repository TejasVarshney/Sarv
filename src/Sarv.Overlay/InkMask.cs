using Sarv.Core.Geometry;

namespace Sarv.Overlay;

/// <summary>The ink of one drawing at one place.</summary>
/// <param name="Pieces">Small rectangles that cover it, in screen pixels of the picture it was made on.</param>
/// <param name="Scale">Every point is scaled and then shifted to get to where it is on the screen.</param>
/// <param name="Tint">Set for a highlight that is finished and fully there.</param>
internal sealed record InkedPlace(Guid Id, IReadOnlyList<RectD> Pieces, double Scale, Pt Shift, Tint? Tint = null);

/// <summary>An even see-through colour. What lies below it can be calculated.</summary>
/// <param name="Area">In screen pixels of the picture, like the pieces.</param>
/// <param name="Label">Letters that belong to it and cannot be seen through.</param>
/// <param name="Brightness">Of the colour, from 0 to 255.</param>
/// <param name="Opacity">How much of what is below it hides, from 0 to 1.</param>
internal sealed record Tint(RectD Area, RectD? Label, double Brightness, double Opacity);

/// <summary>
/// Knows where our own ink is on the screen, and where it was a moment ago, because pictures of the screen can still
/// show it there. Any thread may use it.
/// </summary>
internal sealed class InkMask
{
    /// <summary>For the soft edge of the ink, and for letters that reach out of their line.</summary>
    private const double Margin = 2;
    private static readonly TimeSpan Lingering = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan Remembered = TimeSpan.FromSeconds(1);

    private readonly object _gate = new();
    private readonly List<(InkedPlace Place, TimeSpan Since, TimeSpan Until)> _places = [];

    // While it is left out of captures, and a moment longer, nobody can say whether a picture shows our ink.
    private TimeSpan _leftOutFrom = TimeSpan.MaxValue;
    private TimeSpan _leftOutUntil = TimeSpan.MinValue;

    /// <summary>Call this before painting, so that no picture can show ink that is not known here.</summary>
    public void Painting(IReadOnlyList<InkedPlace> places, TimeSpan now)
    {
        lock (_gate)
        {
            foreach (var place in places)
            {
                var known = _places.FindIndex(p => IsSame(p.Place, place));
                if (known < 0)
                {
                    _places.Add((place, now, TimeSpan.MaxValue));
                }
                else if (_places[known] is var before && (before.Until != TimeSpan.MaxValue || before.Place.Tint != place.Tint))
                {
                    _places[known] = (place, now, TimeSpan.MaxValue);
                }
            }
        }
    }

    /// <summary>Call this after painting. Ink that is no longer in <paramref name="places"/> has just gone.</summary>
    public void Painted(IReadOnlyList<InkedPlace> places, TimeSpan now)
    {
        lock (_gate)
        {
            for (var i = _places.Count - 1; i >= 0; i--)
            {
                var (place, since, until) = _places[i];
                if (until == TimeSpan.MaxValue && !places.Any(p => IsSame(p, place)))
                {
                    _places[i] = (place, since, now + Lingering);
                }
                else if (until < now - Remembered)
                {
                    _places.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>Call this before our ink is left out of captures, and after it was put back.</summary>
    public void LeftOut(bool isLeftOut, TimeSpan now)
    {
        lock (_gate)
        {
            if (!isLeftOut)
            {
                _leftOutUntil = now + Lingering;
            }
            else
            {
                _leftOutFrom = now > _leftOutUntil ? now : _leftOutFrom;
                _leftOutUntil = TimeSpan.MaxValue;
            }
        }
    }

    /// <summary>
    /// Marks every pixel that may show our ink in a picture put together at this time. Under a highlight that has been
    /// there for a while, the picture is put right instead, because a highlight covers all of what it marks.
    /// </summary>
    /// <returns>False when it cannot be said whether a highlight in this area is in the picture. It is left out then.</returns>
    /// <param name="grey">The picture in brightness.</param>
    /// <param name="ignore">Row by row, for an area of the screen that begins at <paramref name="left"/> and <paramref name="top"/>.</param>
    public bool Mark(byte[] grey, bool[] ignore, int left, int top, int width, int height, TimeSpan composedAt)
    {
        var isClear = true;
        lock (_gate)
        {
            var isLeftOut = composedAt >= _leftOutFrom && composedAt <= _leftOutUntil;
            foreach (var (place, since, until) in _places)
            {
                if (until < composedAt)
                {
                    continue;
                }

                if (place.Tint is { } tint)
                {
                    if (isLeftOut)
                    {
                        var (fromX, fromY, toX, toY) = On(place, tint.Area, Margin);
                        isClear &= fromX >= toX || fromY >= toY;
                    }
                    else if (until == TimeSpan.MaxValue && since + Lingering <= composedAt)
                    {
                        SeeThrough(place, tint);
                        continue;
                    }
                }

                foreach (var piece in place.Pieces)
                {
                    Leave(On(place, piece, Margin));
                }
            }
        }

        return isClear;

        (int FromX, int FromY, int ToX, int ToY) On(InkedPlace place, RectD piece, double margin) => (
            Math.Max(0, (int)Math.Floor((piece.X * place.Scale) + place.Shift.X - margin) - left),
            Math.Max(0, (int)Math.Floor((piece.Y * place.Scale) + place.Shift.Y - margin) - top),
            Math.Min(width, (int)Math.Ceiling((piece.Right * place.Scale) + place.Shift.X + margin) - left),
            Math.Min(height, (int)Math.Ceiling((piece.Bottom * place.Scale) + place.Shift.Y + margin) - top));

        void Leave((int FromX, int FromY, int ToX, int ToY) area)
        {
            for (var y = area.FromY; y < area.ToY && area.FromX < area.ToX; y++)
            {
                Array.Fill(ignore, true, (y * width) + area.FromX, area.ToX - area.FromX);
            }
        }

        void SeeThrough(InkedPlace place, Tint tint)
        {
            // At its edges pixels are only partly tinted.
            var (outer, inner) = (On(place, tint.Area, Margin), On(place, tint.Area, -Margin));
            for (var y = outer.FromY; y < outer.ToY; y++)
            {
                for (var x = outer.FromX; x < outer.ToX; x++)
                {
                    var at = (y * width) + x;
                    if (y >= inner.FromY && y < inner.ToY && x >= inner.FromX && x < inner.ToX)
                    {
                        grey[at] = (byte)Math.Clamp(((grey[at] - (tint.Brightness * tint.Opacity)) / (1 - tint.Opacity)) + 0.5, 0, 255);
                    }
                    else
                    {
                        ignore[at] = true;
                    }
                }
            }

            if (tint.Label is { } label)
            {
                Leave(On(place, label, Margin));
            }
        }
    }

    private static bool IsSame(InkedPlace a, InkedPlace b) => a.Id == b.Id && a.Scale == b.Scale && a.Shift == b.Shift;
}
