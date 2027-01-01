using Sarv.Fakes;

namespace Sarv.Board.Tests;

public sealed class ToolbarRestTests : IDisposable
{
    private readonly ManualTime _time = new();
    private readonly ToolbarRest _rest;
    private int _changes;

    public ToolbarRestTests()
    {
        _rest = new(_time);
        _rest.Changed += () => _changes++;
    }

    public void Dispose() => _rest.Dispose();

    [Fact]
    public void Steps_back_while_the_teacher_writes_and_the_pointer_rests()
    {
        Pass(10);
        Assert.False(_rest.IsAway);
        _rest.TeacherWrites = true;
        Assert.True(_rest.IsAway);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void Comes_back_at_once_and_goes_again_when_the_hand_rests()
    {
        _rest.TeacherWrites = true;
        Pass(1);
        Assert.False(_rest.IsAway);
        Pass(1);
        Assert.True(_rest.IsAway);
        _rest.Stir();
        Assert.False(_rest.IsAway);
        Pass(1);
        _rest.Stir();
        Pass(1);
        Assert.False(_rest.IsAway);
        Pass(1);
        Assert.True(_rest.IsAway);
        Assert.Equal(3, _changes);
    }

    /// <summary>Between two blocks the teacher only speaks. It must not come and go with each of them.</summary>
    [Fact]
    public void A_pause_in_the_writing_brings_it_not_back_but_the_end_does()
    {
        _rest.TeacherWrites = true;
        Pass(2);
        _rest.TeacherWrites = false;
        Pass(2);
        _rest.TeacherWrites = true;
        Pass(2);
        Assert.Equal(1, _changes);
        _rest.TeacherWrites = false;
        Pass(10);
        Assert.False(_rest.IsAway);
    }

    [Fact]
    public void Stays_while_it_is_used()
    {
        _rest.IsUsed = true;
        _rest.TeacherWrites = true;
        Pass(10);
        Assert.False(_rest.IsAway);
        _rest.IsUsed = false;
        Pass(2);
        Assert.True(_rest.IsAway);
    }

    private void Pass(double seconds) => _time.Advance(TimeSpan.FromSeconds(seconds));
}
