using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;

namespace Sarv.Windows.Seeing;

/// <summary>Takes the picture of what the student sees, without drawings and without passwords. It never writes one to the disk.</summary>
public sealed class ScreenReader : IScreenReader
{
    /// <summary>From the key going down to a long question's end, the screen stays open. While it is open, Windows copies every change of it.</summary>
    private static readonly TimeSpan OpenFor = TimeSpan.FromSeconds(10);

    /// <summary>A browser can take seconds to say where its password fields are.</summary>
    private static readonly TimeSpan LongestSearch = TimeSpan.FromMilliseconds(300);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Func<ICaptureExcludable?> _drawings;
    private readonly IWindowTracker _windows;
    private readonly TimeProvider _time;
    private readonly IPasswordFields _passwords;
    private readonly Func<MonitorInfo> _atPointer;
    private readonly ScreenCapture _capture;
    private readonly ITimer _close;
    private (IPasswordSearch Search, MonitorInfo Monitor)? _prepared;
    private long _lastUsed;
    private bool _disposed;

    /// <param name="drawings">What is drawn now, or null when nothing is. It is left out of the picture.</param>
    /// <param name="open">Opens a monitor for reading, as <see cref="GraphicsCaptureFrameSource"/> does.</param>
    public ScreenReader(Func<ICaptureExcludable?> drawings, Func<MonitorInfo, IFrameSource> open, IWindowTracker windows, TimeProvider time)
        : this(drawings, open, windows, time, new PasswordFields(windows), Monitors.AtPointer)
    {
    }

    internal ScreenReader(
        Func<ICaptureExcludable?> drawings, Func<MonitorInfo, IFrameSource> open, IWindowTracker windows, TimeProvider time,
        IPasswordFields passwords, Func<MonitorInfo> atPointer)
    {
        (_drawings, _windows, _time, _passwords, _atPointer) = (drawings, windows, time, passwords, atPointer);
        _capture = new ScreenCapture(open);
        _close = time.CreateTimer(_ => _ = CloseAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>How often the screen had to be opened again to be sure that no drawing is in the picture, for reports.</summary>
    public int Reopened => _capture.Reopened;

    public void Prepare() => _ = Task.Run(PrepareAsync);

    public Task<ScreenPicture> TakeAsync(CancellationToken ct) => Task.Run(() => TakeAsync(PointedAt(), ct), ct);

    public Task<ScreenPicture> TakeAsync(MonitorInfo monitor, CancellationToken ct) => Task.Run(() => ReadAsync(monitor, ct), ct);

    public void Dispose()
    {
        _oneAtATime.Wait();
        _disposed = true;
        _capture.Dispose();
        _oneAtATime.Release();
        _close.Dispose();
    }

    private MonitorInfo PointedAt()
    {
        try
        {
            return _atPointer();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new ScreenUnavailableException("Windows does not say which screen the pointer is on.", e);
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "Taking the picture will say what is wrong, if it comes to that.")]
    private async Task PrepareAsync()
    {
        await _oneAtATime.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_disposed)
            {
                var monitor = PointedAt();
                _prepared = (_passwords.Search(monitor), monitor);
                KeepOpen();
                _capture.Prepare(monitor);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceInformation($"The screen could not be got ready: {e.Message}");
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task<ScreenPicture> ReadAsync(MonitorInfo monitor, CancellationToken ct)
    {
        CapturedFrame frame;
        IReadOnlyList<WindowPlace> windows;
        IPasswordSearch search;
        IPasswordSearch? earlier;
        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            earlier = _prepared is { } prepared && prepared.Monitor == monitor ? prepared.Search : null;
            search = _passwords.Search(monitor);
            KeepOpen();
            frame = _drawings() is { } drawings ? _capture.CaptureWithout(drawings, monitor) : _capture.Capture(monitor);
            windows = _windows.All();
        }
        finally
        {
            _oneAtATime.Release();
        }

        // Making pictures smaller takes longer than reading them, so do what can be done during the search.
        var grey = frame.ToGray(0, 0, frame.Width, frame.Height);
        var clean = Blackout.Paint(frame, await FieldsAsync(search, earlier, ct).ConfigureAwait(false));
        var map = PixelMap.For(monitor);
        var small = clean.ToPng(map.ImageWidth, map.ImageHeight);
        ct.ThrowIfCancellationRequested();
        return new(new AiImage(small, map.ImageWidth, map.ImageHeight), map, monitor, grey, windows,
            Task.Run(() => clean.ToPng(clean.Width, clean.Height), CancellationToken.None));
    }

    /// <param name="earlier">What was found when the key went down, for when there is not enough time now.</param>
    private async Task<IReadOnlyList<RectD>> FieldsAsync(IPasswordSearch search, IPasswordSearch? earlier, CancellationToken ct)
    {
        try
        {
            if (await search.Done.WaitAsync(LongestSearch, _time, ct).ConfigureAwait(false))
            {
                return search.Places;
            }
        }
        catch (TimeoutException)
        {
            // Said below.
        }

        Trace.TraceWarning("Not every window could be searched for password fields in time.");
        return [.. search.Places, .. earlier?.Places ?? []];
    }

    private void KeepOpen()
    {
        _lastUsed = _time.GetTimestamp();
        _close.Change(OpenFor, Timeout.InfiniteTimeSpan);
    }

    private async Task CloseAsync()
    {
        await _oneAtATime.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            // It may have been used again while this waited, and timers can be a little early.
            var left = OpenFor - _time.GetElapsedTime(_lastUsed);
            if (left > TimeSpan.Zero)
            {
                _close.Change(left, Timeout.InfiniteTimeSpan);
                return;
            }

            _capture.Close();
            _prepared = null;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }
}
