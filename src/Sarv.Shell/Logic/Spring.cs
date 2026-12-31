namespace Sarv.Shell.Logic;

/// <summary>
/// A value that follows its target: quick at first, then slowing down, without going too far. It arrives after about
/// 350 ms. When the target changes on the way, it goes on from where it is, at the speed it has.
/// </summary>
internal sealed class Spring(double start)
{
    private const double Stiffness = 19.5;
    private double _speed;

    public double Value { get; private set; } = start;

    public double Target { get; set; } = start;

    public bool IsAtRest => Value == Target && _speed == 0;

    public void JumpTo(double value) => (Value, Target, _speed) = (value, value, 0);

    /// <summary>Exact for any length of time, so a late frame changes nothing about the movement.</summary>
    public void Step(TimeSpan time)
    {
        var t = time.TotalSeconds;
        var away = Value - Target;
        var pull = _speed + (Stiffness * away);
        var fade = Math.Exp(-Stiffness * t);
        Value = Target + ((away + (pull * t)) * fade);
        _speed = (_speed - (Stiffness * pull * t)) * fade;
        if (Math.Abs(Value - Target) < 0.1 && Math.Abs(_speed) < 4)
        {
            JumpTo(Target);
        }
    }

    /// <summary>Where it will be after this time.</summary>
    public double After(TimeSpan time)
    {
        var later = new Spring(Value) { Target = Target, _speed = _speed };
        later.Step(time);
        return later.Value;
    }

    /// <summary>Where it will be at each step from now on, until it has arrived.</summary>
    public IReadOnlyList<double> Ahead(TimeSpan step)
    {
        var ahead = new Spring(Value) { Target = Target, _speed = _speed };
        var values = new List<double> { Value };
        while (!ahead.IsAtRest)
        {
            ahead.Step(step);
            values.Add(ahead.Value);
        }

        return values;
    }
}
