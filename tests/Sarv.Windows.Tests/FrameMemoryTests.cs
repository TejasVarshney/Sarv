using Sarv.Core.Geometry;

namespace Sarv.Windows.Tests;

public class FrameMemoryTests
{
    private const int Size = 16;

    private static readonly MonitorInfo Monitor = new("M", new RectD(0, 0, 2, 2), 1, true);

    private readonly FrameMemory _memory = new(Size);

    [Fact]
    public void A_frame_that_was_not_given_back_never_changes()
    {
        var kept = Frame(1);
        for (byte i = 2; i < 10; i++)
        {
            var frame = Frame(i);
            Assert.NotSame(kept.Bgra, frame.Bgra);
            _memory.Recycle(frame);
        }

        Assert.All(kept.Bgra, b => Assert.Equal(1, b));
    }

    [Fact]
    public void A_frame_given_back_is_filled_again()
    {
        var (first, second, third) = (Frame(1), Frame(2), Frame(3));
        var arrays = new[] { first.Bgra, second.Bgra };
        _memory.Recycle(first);
        _memory.Recycle(second);

        // Two are enough for following a page, and more would only fill the memory.
        _memory.Recycle(third);
        Assert.Equal(arrays.ToHashSet(), new[] { Frame(4).Bgra, Frame(5).Bgra }.ToHashSet());
        var sixth = Frame(6);
        Assert.All([.. arrays, third.Bgra], a => Assert.NotSame(a, sixth.Bgra));
    }

    [Fact]
    public void Giving_back_the_same_frame_twice_is_harmless()
    {
        var first = Frame(1);
        _memory.Recycle(first);
        _memory.Recycle(first);
        var (second, third) = (Frame(2), Frame(3));
        Assert.NotSame(second.Bgra, third.Bgra);

        // Its memory belongs to the second frame by now.
        _memory.Recycle(first);
        Assert.NotSame(second.Bgra, Frame(4).Bgra);
        Assert.All(second.Bgra, b => Assert.Equal(2, b));
    }

    [Fact]
    public void A_frame_of_another_size_is_dropped()
    {
        var other = new FrameMemory(Size * 2);
        var large = other.Keep(new(other.Take(), 4, 2, 16, Monitor));
        _memory.Recycle(large);
        Assert.Equal(Size, Frame(1).Bgra.Length);
    }

    /// <summary>The painted copy of a frame shares its other properties, but someone may still hold the frame itself.</summary>
    [Fact]
    public void A_copy_of_a_frame_gives_nothing_back()
    {
        var frame = Frame(1);
        _memory.Recycle(frame with { ComposedAt = TimeSpan.FromSeconds(1) });
        Assert.NotSame(frame.Bgra, Frame(2).Bgra);
    }

    [Fact]
    public void After_closing_nothing_is_kept()
    {
        var frame = Frame(1);
        _memory.Close();
        _memory.Recycle(frame);
        Assert.NotSame(frame.Bgra, Frame(2).Bgra);
    }

    private CapturedFrame Frame(byte content)
    {
        var pixels = _memory.Take();
        Array.Fill(pixels, content);
        return _memory.Keep(new(pixels, 2, 2, 8, Monitor));
    }
}
