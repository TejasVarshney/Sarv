using System.Runtime.CompilerServices;

namespace Sarv.Windows;

/// <summary>
/// Memory for pictures of one size, used again only when the holder of a picture said that they are done with it. A picture
/// of a whole screen takes 9 MB, and following a page needs many of them a second.
/// </summary>
internal sealed class FrameMemory(int size)
{
    private const int Most = 2;

    private readonly object _gate = new();
    private readonly Stack<byte[]> _free = [];

    /// <summary>The frames that may still give their memory back, each once. Those that are never given back do not stay here.</summary>
    private readonly ConditionalWeakTable<CapturedFrame, byte[]> _lent = [];
    private bool _closed;

    /// <summary>With whatever was in it before.</summary>
    public byte[] Take()
    {
        lock (_gate)
        {
            return _free.TryPop(out var pixels) ? pixels : GC.AllocateUninitializedArray<byte>(size);
        }
    }

    /// <summary>Call it with each frame made with <see cref="Take"/>, so that it can be recycled.</summary>
    public CapturedFrame Keep(CapturedFrame frame)
    {
        _lent.Add(frame, frame.Bgra);
        return frame;
    }

    public void Recycle(CapturedFrame frame)
    {
        lock (_gate)
        {
            // A frame of another screen, a copy, or one that was given back before is not known here.
            if (_lent.TryGetValue(frame, out var pixels) && _lent.Remove(frame) && !_closed && _free.Count < Most)
            {
                _free.Push(pixels);
            }
        }
    }

    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            _free.Clear();
        }
    }
}
