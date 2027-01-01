using Sarv.Core.Geometry;

namespace Sarv.Board;

/// <summary>Fingers on the screen: one pans the board, two zoom it. What another hand does at the same time is not theirs.</summary>
internal sealed class Fingers(BoardView view)
{
    /// <summary>A finger is less exact than a mouse.</summary>
    private const double Slack = 10;

    private readonly Dictionary<uint, Pt> _down = [];

    /// <summary>The only finger so far, as long as it may become a tap, and where it came down.</summary>
    private (uint Id, Pt At)? _tap;

    public void Down(Pt at, uint id)
    {
        _down[id] = at;
        _tap = _down.Count == 1 ? (id, at) : null;
    }

    public void Move(Pt at, uint id)
    {
        if (!_down.TryGetValue(id, out var from) || (_tap is { } tap && at.DistanceTo(tap.At) <= Slack))
        {
            return;
        }

        _tap = null;
        _down[id] = at;
        if (_down.Count == 1)
        {
            view.Pan(at.X - from.X, at.Y - from.Y);
            return;
        }

        var other = _down.First(f => f.Key != id).Value;
        view.Pan((at.X - from.X) / 2, (at.Y - from.Y) / 2);
        view.Zoom(Math.Max(1, at.DistanceTo(other)) / Math.Max(1, from.DistanceTo(other)), new((at.X + other.X) / 2, (at.Y + other.Y) / 2));
    }

    /// <returns>Whether it was a tap.</returns>
    public bool Up(uint id)
    {
        var wasTap = _tap?.Id == id;
        _down.Remove(id);
        _tap = null;
        return wasTap;
    }

    /// <summary>Those that are down mean nothing any more, until they come down again.</summary>
    public void End()
    {
        _down.Clear();
        _tap = null;
    }
}
