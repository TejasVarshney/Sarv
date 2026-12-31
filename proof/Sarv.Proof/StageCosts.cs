using System.Diagnostics;
using Sarv.Windows;

namespace Sarv.Proof;

/// <summary>
/// What following a page costs: new memory, the capture's share of it apart from everything else, and how long
/// .NET stopped the program to clean up.
/// </summary>
internal sealed class StageCosts
{
    private long _captured;
    private int _frames;

    /// <summary>How many pictures were read so far.</summary>
    public int Frames => _frames;

    /// <summary>
    /// Set to answer as on a screen where nothing changes, whatever other programs do on this one. Windows sends no
    /// pictures then, so the capture is closed meanwhile.
    /// </summary>
    public volatile bool IsStill;

    /// <summary>Counts what each picture of this source takes.</summary>
    public IFrameSource Counted(Func<IFrameSource> open) => new Counting(open, this);

    public Measurement Start() => new(this);

    private sealed class Counting(Func<IFrameSource> open, StageCosts costs) : IFrameSource
    {
        private IFrameSource? _source = open();

        public FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame)
        {
            if (costs.IsStill)
            {
                _source?.Dispose();
                (_source, frame) = (null, null);
                Thread.Sleep(timeout);
                return FrameStatus.NoChange;
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            _source ??= open();
            var status = _source.TryNext(timeout, out frame);
            Interlocked.Add(ref costs._captured, GC.GetAllocatedBytesForCurrentThread() - before);
            if (frame is not null)
            {
                Interlocked.Increment(ref costs._frames);
            }

            return status;
        }

        public void Dispose() => _source?.Dispose();
    }

    public sealed class Measurement : IDisposable
    {
        private readonly StageCosts _costs;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly (long All, long Captured, int Frames, TimeSpan Paused, int Collections, TimeSpan Used) _before;
        private readonly Thread _watch;
        private volatile bool _done;
        private TimeSpan _longest;

        public Measurement(StageCosts costs)
        {
            _costs = costs;
            _before = Read();
            _watch = new Thread(Watch) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _watch.Start();
        }

        public void Tell()
        {
            Dispose();
            var (now, seconds) = (Read(), _clock.Elapsed.TotalSeconds);
            const double mb = 1048576;
            var (captured, all, frames) = ((now.Captured - _before.Captured) / mb, (now.All - _before.All) / mb, Math.Max(1, now.Frames - _before.Frames));
            Report.Info("pictures", $"{frames} read in {seconds:F1} s ({frames / seconds:F0} a second)");
            Report.Info("capture's memory", $"{captured:F0} MB new, {captured / frames:F2} MB for each picture");
            Report.Info("all other memory", $"{all - captured:F1} MB new, {(all - captured) * 1024 / frames:F0} KB for each picture (with this test's own notes)");
            Report.Info("pauses", $"longest {_longest.TotalMilliseconds:F1} ms, {(now.Paused - _before.Paused).TotalMilliseconds:F0} ms together, {now.Collections - _before.Collections} collections");
            Report.Info("processor", $"{(now.Used - _before.Used) / _clock.Elapsed * 100:F0}% of one core");
        }

        public void Dispose()
        {
            _done = true;
            _watch.Join();
        }

        /// <summary>.NET only tells of the latest pause of each kind, so it is asked often.</summary>
        private void Watch()
        {
            while (!_done)
            {
                foreach (var kind in new[] { GCKind.Ephemeral, GCKind.FullBlocking, GCKind.Background })
                {
                    var info = GC.GetGCMemoryInfo(kind);
                    if (info.Index > _before.Collections)
                    {
                        foreach (var pause in info.PauseDurations)
                        {
                            _longest = pause > _longest ? pause : _longest;
                        }
                    }
                }

                Thread.Sleep(2);
            }
        }

        private (long All, long Captured, int Frames, TimeSpan Paused, int Collections, TimeSpan Used) Read() => (
            GC.GetTotalAllocatedBytes(), Interlocked.Read(ref _costs._captured), _costs._frames,
            GC.GetTotalPauseDuration(), GC.CollectionCount(0), Environment.CpuUsage.TotalTime);
    }
}
