using Sarv.Core.Boards;
using Sarv.Core.Geometry;

namespace Sarv.Board;

/// <summary>
/// A stroke while the student draws it. The thread of the windows adds to it and the drawing thread reads on, so that a
/// long one costs no more than a short one.
/// </summary>
/// <param name="home">The block it is drawn on, or null for the empty board.</param>
/// <param name="origin">The corner of that block when the stroke began. Points count from there.</param>
internal sealed class PenTrail(string? home, Pt origin, string colour, double width)
{
    /// <summary>How far a point goes towards the pointer. The rest takes the steps of the mouse out of the line.</summary>
    private const double Steadiness = 0.65;

    /// <summary>In the window.</summary>
    private const double LeastStep = 1.2;

    private readonly object _gate = new();
    private readonly List<Pt> _points = [];
    private readonly List<double> _pressures = [];
    private volatile PenStroke? _result;

    public string? Home => home;

    public Pt Origin => origin;

    public string Colour => colour;

    public double Width => width;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _points.Count;
            }
        }
    }

    /// <summary>What it has become, with the same points, once it is over.</summary>
    public PenStroke? Result => _result;

    private Pt? Last
    {
        get
        {
            lock (_gate)
            {
                return _points.Count > 0 ? _points[^1] : null;
            }
        }
    }

    /// <param name="place">Where the pen is, on the board.</param>
    /// <param name="pressure">Null when it cannot be told. Then it is as it was before.</param>
    /// <param name="isLast">The line ends exactly there.</param>
    public void Draw(Pt place, double zoom, double? pressure, bool isLast)
    {
        var to = new Pt(place.X - origin.X, place.Y - origin.Y);
        if (Last is { } last)
        {
            if (to.DistanceTo(last) * zoom < (isLast ? 0.1 : LeastStep))
            {
                return;
            }

            to = isLast ? to : new(last.X + ((to.X - last.X) * Steadiness), last.Y + ((to.Y - last.Y) * Steadiness));
        }

        Add(to.Rounded(), pressure);
    }

    private void Add(Pt point, double? pressure)
    {
        lock (_gate)
        {
            // Either all points have one, or none.
            if (_pressures.Count == _points.Count && (pressure ?? _pressures.LastOrDefault(-1)) is >= 0 and var p)
            {
                _pressures.Add(p);
            }

            _points.Add(point);
        }
    }

    /// <summary>Adds all points from this one on to the lists, up to this many in all.</summary>
    public void Read(int count, List<Pt> points, List<double> pressures)
    {
        lock (_gate)
        {
            points.AddRange(_points.GetRange(points.Count, count - points.Count));
            if (_pressures.Count > 0)
            {
                pressures.AddRange(_pressures.GetRange(pressures.Count, count - pressures.Count));
            }
        }
    }

    /// <param name="hasHome">When its block is gone, the stroke stays where it was drawn, on the board itself.</param>
    public PenStroke End(bool hasHome)
    {
        lock (_gate)
        {
            var stroke = new PenStroke([.. _points], colour, width) { Pressures = _pressures.Count > 0 ? [.. _pressures] : null };
            if (hasHome || home is null)
            {
                return _result = stroke;
            }

            return stroke with { Points = [.. _points.Select(p => new Pt(p.X + origin.X, p.Y + origin.Y).Rounded())] };
        }
    }
}
