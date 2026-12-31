using Sarv.Core.Geometry;

namespace Sarv.Core.Tracking;

/// <summary>
/// The marked thing itself, as it looked when it was marked. Most of a window can scroll while the marked thing
/// stays, such as a toolbar button, or the other way round, so the thing has to be looked at too.
/// </summary>
internal sealed class Spot
{
    private const int EnoughPixels = 200;
    private const int Step = 20;
    private const int MostGrowth = 80;

    private readonly ShiftEstimator.Detail _first;
    private readonly int _left;
    private readonly int _top;
    private readonly int _right;
    private readonly int _bottom;
    private readonly int _pixels;

    public Spot(ShiftEstimator.Detail first, RectD drawing)
    {
        _first = first;

        // A spot with little on it is known by what is around it.
        for (var growth = 4; ; growth += Step)
        {
            var area = drawing.Inflate(growth).Intersect(new(0, 0, first.Width, first.Height));
            (_left, _top, _right, _bottom) = ((int)area.X, (int)area.Y, (int)area.Right, (int)area.Bottom);
            _pixels = CountDetailed();
            if (_pixels >= EnoughPixels || growth > MostGrowth)
            {
                return;
            }
        }
    }

    /// <summary>
    /// How much the picture now, at this offset from where the thing was marked, looks like it: 1 for the same,
    /// about 0 for something else, or null when too little of it is in sight to tell. This is the correlation of the
    /// two, which stays high when the thing changes colour because the pointer is on it.
    /// </summary>
    public double? LikenessAt(ShiftEstimator.Detail now, Pt offset)
    {
        if (_pixels < EnoughPixels || Math.Abs(offset.X) > now.Width || Math.Abs(offset.Y) > now.Height)
        {
            return null;
        }

        var (dx, dy) = ((int)offset.X, (int)offset.Y);
        int inSight = 0;
        long n = 0, sumA = 0, sumB = 0, squareA = 0, squareB = 0, product = 0;
        for (var y = Math.Max(_top, -dy); y < Math.Min(_bottom, now.Height - dy); y++)
        {
            for (var x = Math.Max(_left, -dx); x < Math.Min(_right, now.Width - dx); x++)
            {
                var (at, atNow) = ((y * now.Width) + x, ((y + dy) * now.Width) + x + dx);
                if ((_first.Usable[at] & now.Usable[atNow]) == 0)
                {
                    continue;
                }

                inSight += _first.Detailed[at] & 1;
                var (a, b) = (_first.Pixels[at], now.Pixels[atNow]);
                n++;
                sumA += a;
                sumB += b;
                squareA += a * a;
                squareB += b * b;
                product += a * b;
            }
        }

        if (inSight * 2 < _pixels)
        {
            return null;
        }

        var (spreadA, spreadB) = ((double)((n * squareA) - (sumA * sumA)), (double)((n * squareB) - (sumB * sumB)));
        return spreadA > 0 && spreadB > 0 ? ((n * product) - (sumA * sumB)) / Math.Sqrt(spreadA * spreadB) : 0;
    }

    private int CountDetailed()
    {
        var count = 0;
        for (var y = _top; y < _bottom; y++)
        {
            for (var x = _left; x < _right; x++)
            {
                count += _first.Detailed[(y * _first.Width) + x] != 0 ? 1 : 0;
            }
        }

        return count;
    }
}
