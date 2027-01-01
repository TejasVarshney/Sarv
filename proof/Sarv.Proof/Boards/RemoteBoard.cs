using System.Diagnostics;
using System.Globalization;
using Sarv.Core.Script;
using Sarv.Proof.Island;

namespace Sarv.Proof.Boards;

/// <summary>The app with only its blackboard. See TestBoard in Sarv.Shell.</summary>
internal sealed class RemoteBoard : RemoteSarv
{
    public RemoteBoard(params string[] more)
        : base(["--test-board", "--obey", "--visible-to-capture", .. more]) => Answer();

    public long Memory
    {
        get
        {
            Process.Refresh();
            return Process.PrivateMemorySize64;
        }
    }

    public TimeSpan Processor
    {
        get
        {
            Process.Refresh();
            return Process.TotalProcessorTime;
        }
    }

    /// <summary>Takes the answer to an order that was only told.</summary>
    public void Heard() => Answer();

    public void WaitUntilStill(double seconds)
    {
        for (var clock = Stopwatch.StartNew(); Ask("going") == "yes"; Thread.Sleep(10))
        {
            if (clock.Elapsed.TotalSeconds > seconds)
            {
                throw new TimeoutException("The blackboard takes too long.");
            }
        }
    }

    /// <summary>Puts blocks of every kind on the board until it has so many.</summary>
    public void AddUntil(int blocks)
    {
        for (var i = int.Parse(Ask("blocks"), CultureInfo.InvariantCulture); i < blocks; i++)
        {
            Ask($"add {ScriptWriter.Line(BlocksProof.Contents[i % BlocksProof.Contents.Length])}");
        }
    }

    /// <summary>The time between all frames since the last call, in ms.</summary>
    public List<double> Frames() => [.. Ask("frames").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(g => double.Parse(g, CultureInfo.InvariantCulture))];
}
