using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Graphics.Dwm;

namespace Sarv.Windows;

/// <summary>
/// Takes pictures of a monitor, reopening the source when Windows cuts it off. Not safe to use from two
/// threads at once.
/// </summary>
public sealed class ScreenCapture(Func<MonitorInfo, IFrameSource> open) : IDisposable
{
    private static readonly TimeSpan FirstFrame = TimeSpan.FromMilliseconds(500);

    // Long enough for Windows to redraw the screen without the drawings, even at a low refresh rate.
    private static readonly TimeSpan Redraw = TimeSpan.FromMilliseconds(50);

    private IFrameSource? _source;
    private MonitorInfo? _monitor;
    private CapturedFrame? _last;

    /// <summary>The screen as it is now, with our drawings. Returns the same frame again if nothing changed.</summary>
    /// <exception cref="ScreenUnavailableException">The screen cannot be captured now. A later call may work.</exception>
    public CapturedFrame Capture(MonitorInfo m) => Next(m, TimeSpan.Zero);

    /// <summary>The screen as it is now, without our drawings.</summary>
    /// <exception cref="ScreenUnavailableException">The screen cannot be captured now. A later call may work.</exception>
    public CapturedFrame CaptureWithout(ICaptureExcludable drawings, MonitorInfo m)
    {
        // The picture being put together at this moment still has the drawings, and is dated up to one refresh
        // from now. The extra half refresh covers small errors in that date.
        var goneFrom = Stopwatch.GetElapsedTime(0) + (RefreshTime() * 1.5);
        drawings.SetExcludedFromCapture(true);
        try
        {
            var waited = Stopwatch.StartNew();
            CapturedFrame frame;
            do
            {
                var left = Redraw - waited.Elapsed;
                frame = Next(m, left > TimeSpan.Zero ? left : TimeSpan.Zero);
            }
            while (frame.ComposedAt < goneFrom && waited.Elapsed < Redraw);

            // If no newer picture came, the screen did not change, so nothing visible was hidden.
            return frame;
        }
        finally
        {
            drawings.SetExcludedFromCapture(false);
        }
    }

    public void Dispose() => Close();

    /// <summary>The longer of the screen's refresh and Windows' own, which can be slower to save power.</summary>
    private static unsafe TimeSpan RefreshTime()
    {
        var timing = new DWM_TIMING_INFO { cbSize = (uint)sizeof(DWM_TIMING_INFO) };
        if (PInvoke.DwmGetCompositionTimingInfo(default, &timing).Failed)
        {
            return TimeSpan.FromSeconds(1 / 60.0);
        }

        return TimeSpan.FromSeconds(Math.Max(Seconds(timing.rateRefresh), Seconds(timing.rateCompose)));

        static double Seconds(UNSIGNED_RATIO rate) => rate.uiNumerator == 0 ? 1 / 60.0 : (double)rate.uiDenominator / rate.uiNumerator;
    }

    private CapturedFrame Next(MonitorInfo m, TimeSpan wait)
    {
        if (_monitor != m)
        {
            Close();
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            Open(m, lastAttempt: attempt == 1);
            if (_source is null)
            {
                continue;
            }

            switch (_source.TryNext(_last is null ? FirstFrame : wait, out var frame))
            {
                case FrameStatus.Ok:
                    return _last = frame!;
                case FrameStatus.NoChange when _last is not null:
                    return _last;
                default:
                    Close();
                    break;
            }
        }

        throw new ScreenUnavailableException("Windows is not letting the screen be captured right now.");
    }

    [SuppressMessage("Design", "CA1031", Justification = "Any failure to open means the same to the caller.")]
    private void Open(MonitorInfo m, bool lastAttempt)
    {
        if (_source is not null)
        {
            return;
        }

        try
        {
            _source = open(m);
            _monitor = m;
        }
        catch (Exception e)
        {
            if (lastAttempt)
            {
                throw new ScreenUnavailableException("Windows is not letting the screen be captured right now.", e);
            }
        }
    }

    private void Close()
    {
        _source?.Dispose();
        _source = null;
        _monitor = null;
        _last = null;
    }
}
