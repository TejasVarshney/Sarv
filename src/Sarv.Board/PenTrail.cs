using Sarv.Core.Boards;
using Sarv.Core.Geometry;

namespace Sarv.Board;

/// <summary>
/// A stroke while the student draws it. The thread of the windows adds to it and the drawing thread reads on, so that a
/// long one costs no more than a short one.
/// </summary>
/// <param name="home">The block it is drawn on, or null for the empty board. Points count from its corner.</param>
internal sealed class PenTrail(string? home, string colour, double width)
{
    private readonly object _gate = new();
    private readonly List<Pt> _points = [];
    private readonly List<double> _pressures = [];
    private volatile PenStroke? _result;

    public string? Home => home;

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

    public Pt? Last
    {
        get
        {
            lock (_gate)
            {
                return _points.Count > 0 ? _points[^1] : null;
            }
        }
    }

    /// <param name="pressure">Null when it cannot be told. Then it is as it was before.</param>
    public void Add(Pt point, double? pressure)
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

    public PenStroke End()
    {
        lock (_gate)
        {
            return _result = new([.. _points], colour, width) { Pressures = _pressures.Count > 0 ? [.. _pressures] : null };
        }
    }
}
