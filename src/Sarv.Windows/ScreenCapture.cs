using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Windows.Win32;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;

namespace Sarv.Windows;

/// <summary>
/// Takes pictures of a monitor, reopening the source when Windows cuts it off. Not safe to use from two
/// threads at once.
/// </summary>
public sealed class ScreenCapture : IDisposable
{
    private static readonly TimeSpan FirstFrame = TimeSpan.FromMilliseconds(500);

    // Long enough for Windows to redraw the screen without the drawings, with time left to see that nothing came.
    private static readonly TimeSpan LeastRedraw = TimeSpan.FromMilliseconds(50);
    private const int RedrawRefreshes = 4;

    private readonly Func<MonitorInfo, IFrameSource> _open;
    private readonly Func<MonitorInfo, TimeSpan> _refreshTime;
    private IFrameSource? _source;
    private MonitorInfo? _monitor;
    private CapturedFrame? _last;

    public ScreenCapture(Func<MonitorInfo, IFrameSource> open)
        : this(open, RefreshTime)
    {
    }

    internal ScreenCapture(Func<MonitorInfo, IFrameSource> open, Func<MonitorInfo, TimeSpan> refreshTime) =>
        (_open, _refreshTime) = (open, refreshTime);

    /// <summary>The screen as it is now, with our drawings. Returns the same frame again if nothing changed.</summary>
    /// <exception cref="ScreenUnavailableException">The screen cannot be captured now. A later call may work.</exception>
    public CapturedFrame Capture(MonitorInfo m) => Next(m, TimeSpan.Zero);

    /// <summary>How often no new picture came after hiding the drawings, so that the screen had to be opened again.</summary>
    public int Reopened { get; private set; }

    /// <summary>
    /// The screen as it is now, without our drawings. It never returns a picture that may still show them: only one that
    /// Windows put together after they were hidden.
    /// </summary>
    /// <exception cref="ScreenUnavailableException">The screen cannot be captured now. A later call may work.</exception>
    public CapturedFrame CaptureWithout(ICaptureExcludable drawings, MonitorInfo m)
    {
        var refresh = _refreshTime(m);
        var redraw = refresh * RedrawRefreshes > LeastRedraw ? refresh * RedrawRefreshes : LeastRedraw;
        drawings.SetExcludedFromCapture(true);
        try
        {
            // The picture being put together at this moment still has the drawings, and is dated up to one refresh
            // from now. The extra half refresh covers small errors in that date.
            var goneFrom = Stopwatch.GetElapsedTime(0) + (refresh * 1.5);
            if (NewerThan(goneFrom, m, redraw) is { } frame)
            {
                return frame;
            }

            // Either the drawings were out of sight, so that hiding them changed nothing, or Windows was held up and the
            // drawings are still in the last picture. Opening the screen again makes Windows put a new one together.
            Reopened++;
            Close();
            return NewerThan(goneFrom, m, FirstFrame)
                ?? throw new ScreenUnavailableException("Windows gave no picture without the drawings.");
        }
        finally
        {
            drawings.SetExcludedFromCapture(false);
        }
    }

    /// <summary>Opens the screen ahead of time, so that the next picture is quick.</summary>
    /// <exception cref="ScreenUnavailableException">The screen cannot be captured now. A later call may work.</exception>
    internal void Prepare(MonitorInfo m)
    {
        if (_source is null || _monitor != m)
        {
            Next(m, TimeSpan.Zero);
        }
    }

    /// <summary>Lets go of the screen until the next picture.</summary>
    internal void Close()
    {
        _source?.Dispose();
        _source = null;
        _monitor = null;
        _last = null;
    }

    public void Dispose() => Close();

    /// <summary>
    /// The longest of the monitor's own refresh, the main monitor's, and Windows' own, which can be slower to save
    /// power.
    /// </summary>
    private static unsafe TimeSpan RefreshTime(MonitorInfo m)
    {
        var settings = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
        var known = PInvoke.EnumDisplaySettings(m.DeviceName, ENUM_DISPLAY_SETTINGS_MODE.ENUM_CURRENT_SETTINGS, ref settings)
            && settings.dmDisplayFrequency > 1;
        var own = known ? 1.0 / settings.dmDisplayFrequency : 1 / 60.0;

        var timing = new DWM_TIMING_INFO { cbSize = (uint)sizeof(DWM_TIMING_INFO) };
        if (PInvoke.DwmGetCompositionTimingInfo(default, &timing).Failed)
        {
            return TimeSpan.FromSeconds(Math.Max(own, 1 / 60.0));
        }

        return TimeSpan.FromSeconds(Math.Max(own, Math.Max(Seconds(timing.rateRefresh), Seconds(timing.rateCompose))));

        static double Seconds(UNSIGNED_RATIO rate) => rate.uiNumerator == 0 ? 1 / 60.0 : (double)rate.uiDenominator / rate.uiNumerator;
    }

    /// <summary>The first picture put together after this moment, or null when none came in time.</summary>
    private CapturedFrame? NewerThan(TimeSpan moment, MonitorInfo m, TimeSpan patience)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var left = patience - waited.Elapsed;
            var frame = Next(m, left > TimeSpan.Zero ? left : TimeSpan.Zero);
            if (frame.ComposedAt >= moment)
            {
                return frame;
            }

            if (waited.Elapsed >= patience)
            {
                return null;
            }
        }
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
            _source = _open(m);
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
}
