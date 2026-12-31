using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Ink;
using Sarv.Windows;

namespace Sarv.Overlay;

/// <summary>
/// The drawings on the student's screen. What is drawn is kept under a lock, so that every call takes effect at once.
/// One thread places the drawings, moves the pen and paints; it sleeps while nothing changes.
/// </summary>
public sealed class DrawingStage : IDrawingStage, ICaptureExcludable
{
    private static readonly TimeSpan NextLook = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan LongestSearch = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan BeforeTryingAgain = TimeSpan.FromSeconds(1);

    private readonly IWindowTracker _windows;
    private readonly ISettingsStore _settings;
    private readonly TimeProvider _time;
    private readonly Func<IReadOnlyList<MonitorInfo>> _listMonitors;
    private readonly Func<MonitorInfo, IStageCanvas> _makeCanvas;
    private readonly InkMask _ink = new();
    private readonly PageFollower _follower;
    private readonly AutoResetEvent _wake = new(false);
    private readonly ITimer _alarm;
    private readonly Thread _thread;

    private readonly object _gate = new();
    private readonly List<Answer> _answers = [];
    private readonly List<StageItem> _items = [];
    private readonly List<Leaving> _leaving = [];
    private readonly List<Guid> _gone = [];
    private bool _hidden;
    private Fade _curtain = Fade.At(1);
    private bool _stopping;

    // Set from any thread, and taken back by the drawing thread before it looks.
    private volatile bool _placesStale;
    private volatile bool _monitorsStale = true;
    private volatile bool _repaint;

    // Only the drawing thread uses these, except that adding and excluding canvases takes the lock.
    private readonly object _canvasGate = new();
    private readonly Dictionary<string, Shown> _canvases = [];
    private IReadOnlyList<MonitorInfo> _monitors = [];
    private bool _excluded;

    /// <param name="open">Opens the pictures of a monitor, for following a page.</param>
    public DrawingStage(IWindowTracker windows, Func<MonitorInfo, IFrameSource> open, ISettingsStore settings, TimeProvider time)
        : this(windows, open, settings, time, Monitors.All, m => new OverlayCanvas(new OverlayWindow(m)))
    {
    }

    internal DrawingStage(
        IWindowTracker windows, Func<MonitorInfo, IFrameSource> open, ISettingsStore settings, TimeProvider time,
        Func<IReadOnlyList<MonitorInfo>> listMonitors, Func<MonitorInfo, IStageCanvas> makeCanvas)
    {
        (_windows, _settings, _time, _listMonitors, _makeCanvas) = (windows, settings, time, listMonitors, makeCanvas);
        _alarm = time.CreateTimer(_ => _wake.Set(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _follower = new(open, windows, time, _ink);
        _follower.Moved += OnPageMoved;
        _windows.Changed += OnWindowsChanged;
        _follower.Start();
        _thread = new Thread(Run) { IsBackground = true, Name = "Sarv drawing" };
        _thread.Start();
    }

    public event Action? Changed;

    public bool HasDrawings
    {
        get
        {
            lock (_gate)
            {
                return _items.Exists(i => i.Started is not null);
            }
        }
    }

    /// <summary>For the screen reader: this, or null while no ink is on any screen. Cleared drawings take a moment to fade.</summary>
    public ICaptureExcludable? InSight
    {
        get
        {
            lock (_gate)
            {
                return _leaving.Count > 0 || _items.Exists(i => i.Started is not null) ? this : null;
            }
        }
    }

    public IReadOnlyList<DrawnItem> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items.Where(i => i.Started is not null).Select(i => i.Drawn)];
            }
        }
    }

    public bool Hidden
    {
        get
        {
            lock (_gate)
            {
                return _hidden;
            }
        }

        set
        {
            lock (_gate)
            {
                if (_hidden == value)
                {
                    return;
                }

                _hidden = value;
                _curtain = _curtain.To(value ? DrawnState.WindowHidden : DrawnState.Visible, Now);
            }

            _wake.Set();
            Tell();
        }
    }

    private TimeSpan Now => _time.GetElapsedTime(0);

    public void Begin(Guid answer, ScreenPicture picture)
    {
        lock (_gate)
        {
            if (_stopping)
            {
                return;
            }

            _answers.Add(new(answer, picture));
        }

        _wake.Set();
    }

    public Task DrawAsync(Guid answer, ScriptCommand command, CancellationToken ct)
    {
        StageItem item;
        lock (_gate)
        {
            if (_answers.Find(a => a.Id == answer) is not { } known || command.Area() is null)
            {
                return Task.CompletedTask;
            }

            item = new(answer, command, known.Picture, new(_settings.Current.PenColour, known.Picture.Monitor.Scale), Now);
            _items.Add(item);
        }

        var cancelling = ct.Register(() =>
        {
            lock (_gate)
            {
                item.IsCompleted = true;
            }

            item.Done.TrySetResult();
            _wake.Set();
        });
        _ = item.Done.Task.ContinueWith(_ => cancelling.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        _wake.Set();
        return item.Done.Task;
    }

    public void End(Guid answer)
    {
        lock (_gate)
        {
            if (_answers.Find(a => a.Id == answer) is { } known)
            {
                known.HasEnded = true;
                ForgetFinishedAnswers();
            }
        }

        _wake.Set();
    }

    public bool IsUnmoved(Guid answer, RectD area)
    {
        ScreenPicture picture;
        lock (_gate)
        {
            if (_answers.Find(a => a.Id == answer) is not { } known)
            {
                return false;
            }

            picture = known.Picture;
        }

        return _follower.IsUnmoved(picture, area);
    }

    public void UndoLast()
    {
        Guid? last;
        lock (_gate)
        {
            last = _items.Count > 0 ? _items[^1].Scene.AnswerId : null;
        }

        if (last is { } answer)
        {
            Remove(answer);
        }
    }

    public void Remove(Guid answer) => Take(id => id == answer);

    public void Clear() => Take(_ => true);

    public void SetExcludedFromCapture(bool excluded)
    {
        lock (_canvasGate)
        {
            if (excluded)
            {
                _ink.LeftOut(true, Now);
            }

            try
            {
                _excluded = excluded;
                foreach (var shown in _canvases.Values)
                {
                    shown.Canvas.SetExcludedFromCapture(excluded);
                }
            }
            finally
            {
                if (!excluded)
                {
                    _ink.LeftOut(false, Now);
                }
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_stopping)
            {
                return;
            }

            _stopping = true;
        }

        _windows.Changed -= OnWindowsChanged;
        _wake.Set();
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join();
        }

        _follower.Dispose();
        _alarm.Dispose();
    }

    private void OnWindowsChanged()
    {
        _placesStale = true;
        _wake.Set();
        _follower.Wake();
    }

    private void OnPageMoved()
    {
        _placesStale = true;
        _wake.Set();
    }

    private void OnMonitorChanged()
    {
        (_monitorsStale, _placesStale, _repaint) = (true, true, true);
        _wake.Set();
    }

    private void Take(Predicate<Guid> which)
    {
        bool any;
        lock (_gate)
        {
            var now = Now;
            _answers.RemoveAll(a => which(a.Id));
            foreach (var item in _items.Where(i => which(i.Scene.AnswerId)))
            {
                item.Done.TrySetResult();
                if (item.Started is null)
                {
                    item.Ink?.Dispose();
                }
                else
                {
                    _leaving.Add(new(item, item.SinceStart(now), item.Fade.To(DrawnState.WindowClosed, now)));
                }
            }

            any = _items.RemoveAll(i => which(i.Scene.AnswerId)) > 0;
        }

        _wake.Set();
        if (any)
        {
            Tell();
        }
    }

    private void ForgetFinishedAnswers() =>
        _answers.RemoveAll(a => a.HasEnded && !_items.Exists(i => i.Scene.AnswerId == a.Id));

    [SuppressMessage("Design", "CA1031", Justification = "A fault in a listener must not end the drawing thread.")]
    private void Tell()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"A listener to the drawings failed: {e}");
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "A fault costs the drawings that are being made, not the whole program.")]
    private void Run()
    {
        var notBefore = TimeSpan.MinValue;
        while (true)
        {
            lock (_gate)
            {
                if (_stopping)
                {
                    break;
                }
            }

            TimeSpan? next;
            if (Now < notBefore)
            {
                next = notBefore;
            }
            else
            {
                try
                {
                    (var frames, var inked, var changed, next) = Round();
                    Follow();
                    if (changed)
                    {
                        Tell();
                    }

                    // Painting waits for the screen, so while something moves there is no other wait.
                    if (Paint(frames, inked, ref next))
                    {
                        continue;
                    }
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    Failed(_ => true, e);
                    (_monitorsStale, _placesStale, _repaint) = (true, true, true);
                    next = notBefore = Now + BeforeTryingAgain;
                }
            }

            _alarm.Change(next is { } due ? TimeSpan.FromTicks(Math.Max(0, (due - Now).Ticks)) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _wake.WaitOne();
        }

        Close();
    }

    private (Dictionary<string, List<InkedItem>> Frames, List<InkedPlace> Inked, bool Changed, TimeSpan? Next) Round()
    {
        Prepare();
        return Advance();
    }

    /// <summary>Lays out the text and strokes of new drawings, and opens overlays early, without keeping anyone waiting.</summary>
    [SuppressMessage("Design", "CA1031", Justification = "One drawing that cannot be made must not stop the others.")]
    private void Prepare()
    {
        List<StageItem> fresh;
        List<MonitorInfo> soon;
        lock (_gate)
        {
            fresh = _items.FindAll(i => i.Ink is null);
            soon = _answers.FindAll(a => !a.IsReady).ConvertAll(a => a.Picture.Monitor);
            _answers.ForEach(a => a.IsReady = true);
        }

        // While there is no overlay, nobody hears of a new monitor.
        if (_monitorsStale || soon.Count > 0)
        {
            _monitorsStale = false;
            var before = _monitors;
            _monitors = _listMonitors();
            if (!_monitors.SequenceEqual(before))
            {
                _placesStale = true;
            }
        }

        foreach (var monitor in soon)
        {
            try
            {
                // The first drawing of the day would otherwise wait for the font and the graphics card.
                _ = Handwriting.Shared;
                CanvasFor(monitor);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Trace.TraceWarning($"An overlay could not be opened yet: {e.Message}");
            }
        }

        foreach (var item in fresh)
        {
            try
            {
                var ink = StageItem.Prepare(item.Scene, item.Style);
                lock (_gate)
                {
                    if (_items.Contains(item))
                    {
                        item.Prepared(ink);
                    }
                    else
                    {
                        ink.Dispose();
                    }
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                lock (_gate)
                {
                    _items.Remove(item);
                }

                item.Done.TrySetException(e);
            }
        }
    }

    /// <summary>Brings everything to this moment and says what each monitor shows, and when to look again.</summary>
    private (Dictionary<string, List<InkedItem>> Frames, List<InkedPlace> Inked, bool Changed, TimeSpan? Next) Advance()
    {
        lock (_gate)
        {
            var now = Now;
            var changed = false;
            TimeSpan? next = null;
            void Again(TimeSpan at) => next = next is { } sooner && sooner < at ? sooner : at;

            // Taken back only when it was set, and before anything is read: a change after this comes with another round.
            var stale = _placesStale;
            if (stale)
            {
                _placesStale = false;
            }

            var follows = _settings.Current.DrawingsFollow;
            foreach (var item in _items.Where(i => i.Ink is not null))
            {
                if (item.Started is null)
                {
                    // Where the page is now is found out first, but nobody waits long for that.
                    if (follows && !_follower.Find(item.Scene.Id).IsKnown && !item.IsCompleted && !_hidden && now < item.Asked + LongestSearch)
                    {
                        Again(item.Asked + LongestSearch);
                        continue;
                    }

                    if (follows)
                    {
                        item.Move(Locate(item), now);
                    }

                    Start(item, now);
                    changed = true;
                }
                else if (stale && follows)
                {
                    changed |= item.Move(Locate(item), now);
                }

                var ends = item.Started!.Value + item.Ink!.Duration;
                if (item.IsCompleted || now >= ends)
                {
                    item.Done.TrySetResult();
                }
                else
                {
                    Again(_hidden ? ends : now + NextLook);
                }

                if (item.Fade.IsRunning(now))
                {
                    Again(now + NextLook);
                }
            }

            foreach (var gone in _leaving.Where(l => !l.Fade.IsRunning(now)).ToList())
            {
                _leaving.Remove(gone);
                _gone.Add(gone.Item.Scene.Id);
                gone.Item.Ink!.Dispose();
            }

            if (_leaving.Count > 0 || _curtain.IsRunning(now))
            {
                Again(now + NextLook);
            }

            var frames = _monitors.ToDictionary(m => m.DeviceName, m => _leaving
                .Select(l => Show(l.Item, l.SinceStart, l.Fade, now, m))
                .Concat(_items.Where(i => i.Started is not null).Select(i => Show(i, i.SinceStart(now), i.Fade, now, m)))
                .OfType<InkedItem>().ToList());
            var inked = _leaving.Select(l => Inked(l.Item, isWhole: false))
                .Concat(_items.Where(i => i.Started is not null && i.Fade.Opacity(now) > 0)
                    .Select(i => Inked(i, i.SinceStart(now) >= i.Ink!.Duration && i.Fade.Opacity(now) == 1 && _curtain.Opacity(now) == 1)))
                .ToList();
            return (frames, inked, changed, next);
        }
    }

    private static InkedPlace Inked(StageItem item, bool isWhole) =>
        new(item.Scene.Id, item.Pieces, item.Place.Scale, item.Place.Shift, isWhole ? item.Tint : null);

    /// <summary>Tells the follower which pages matter now.</summary>
    private void Follow()
    {
        List<string> answering;
        List<Followed> drawings;
        lock (_gate)
        {
            answering = _hidden ? [] : [.. _answers.Where(a => !a.HasEnded).Select(a => a.Picture.Monitor.DeviceName).Distinct()];
            drawings = !_settings.Current.DrawingsFollow ? [] : [.. _items.Where(i => i.Ink is not null).Select(i => new Followed(
                i.Scene.Id, i.Scene.AnswerId, i.Picture, i.Home, i.Spot,
                !_hidden && (i.Started is null || i.Place.State is DrawnState.Visible or DrawnState.Faint or DrawnState.ScrolledAway)))];
        }

        _follower.Want(_monitors, answering, drawings);
    }

    private Placement Locate(StageItem item) =>
        StageLogic.Locate(item.Home, item.Spot, _windows, _monitors, _follower.Find(item.Scene.Id).Follow, item.Place);

    private void Start(StageItem item, TimeSpan now)
    {
        var monitor = StageLogic.MonitorOf(item.Place.Map(item.Spot), _monitors) ?? item.Picture.Monitor;
        var others = _items.Where(i => i.Started is not null && i.Drawn.IsInSight).SelectMany(i => i.Taken()).ToList();
        item.Start(now, monitor.Bounds, others);
    }

    /// <summary>Null when nothing of it is on this monitor.</summary>
    private InkedItem? Show(StageItem item, TimeSpan sinceStart, Fade fade, TimeSpan now, MonitorInfo monitor)
    {
        var opacity = (float)(fade.Opacity(now) * _curtain.Opacity(now));
        if (opacity <= 0 || item.Place.Map(item.InkBounds).Intersect(monitor.Bounds).Width <= 0)
        {
            return null;
        }

        return new(item.Scene, item.Style, sinceStart, opacity, item.LabelAt, item.Place.Scale, item.Place.Shift);
    }

    /// <summary>Paints the monitors that show something else than before. False when there was none.</summary>
    [SuppressMessage("Design", "CA1031", Justification = "Whatever goes wrong in the graphics card is told to who asked for the drawing.")]
    private bool Paint(Dictionary<string, List<InkedItem>> frames, List<InkedPlace> inked, ref TimeSpan? next)
    {
        List<Guid> gone;
        lock (_gate)
        {
            gone = [.. _gone];
            _gone.Clear();
        }

        var repaint = _repaint;
        if (repaint)
        {
            _repaint = false;
        }

        var painted = false;
        _ink.Painting(inked, Now);
        foreach (var (name, items) in frames)
        {
            var shown = _canvases.GetValueOrDefault(name);
            if (shown is not null && repaint)
            {
                shown.Items = null;
            }

            if (items.Count == 0 && shown is not { IsVisible: true })
            {
                continue;
            }

            if (shown?.Items is { } before && before.SequenceEqual(items))
            {
                continue;
            }

            if (shown?.TryAgainAt is { } later && later > Now)
            {
                next = next is { } sooner && sooner < later ? sooner : later;
                continue;
            }

            try
            {
                shown ??= CanvasFor(_monitors.First(m => m.DeviceName == name));
                shown.Canvas.Render(items);
                (shown.Items, shown.TryAgainAt) = (items, null);
                if (shown.IsVisible != items.Count > 0)
                {
                    shown.IsVisible = items.Count > 0;
                    (shown.IsVisible ? (Action)shown.Canvas.Show : shown.Canvas.Hide)();
                }

                painted = true;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Failed(id => items.Exists(s => s.Item.Id == id), e);
                var retry = Now + BeforeTryingAgain;
                if (shown is not null)
                {
                    (shown.Items, shown.TryAgainAt) = (null, retry);
                }

                next = retry;
            }
        }

        foreach (var (name, shown) in _canvases)
        {
            if (gone.Count > 0)
            {
                shown.Canvas.Forget(gone);
            }

            if (shown.IsVisible && !frames.ContainsKey(name))
            {
                // Its monitor was unplugged.
                shown.Canvas.Hide();
                (shown.IsVisible, shown.Items) = (false, null);
            }
        }

        _ink.Painted(inked, Now);
        return painted;
    }

    /// <summary>Who waits for these drawings is told. The drawings stay, and are painted as soon as that works again.</summary>
    private void Failed(Predicate<Guid> which, Exception why)
    {
        Trace.TraceError($"Drawing on the screen failed: {why}");
        lock (_gate)
        {
            foreach (var item in _items.Where(i => which(i.Scene.Id)))
            {
                item.IsCompleted = true;
                item.Done.TrySetException(why);
            }
        }
    }

    private Shown CanvasFor(MonitorInfo monitor)
    {
        if (_canvases.TryGetValue(monitor.DeviceName, out var known))
        {
            return known;
        }

        var shown = new Shown(_makeCanvas(monitor));
        shown.Canvas.MonitorChanged += OnMonitorChanged;
        lock (_canvasGate)
        {
            if (_excluded)
            {
                shown.Canvas.SetExcludedFromCapture(true);
            }

            return _canvases[monitor.DeviceName] = shown;
        }
    }

    private void Close()
    {
        lock (_gate)
        {
            foreach (var item in _items)
            {
                item.Done.TrySetResult();
                item.Ink?.Dispose();
            }

            _items.Clear();
            _answers.Clear();
        }

        lock (_canvasGate)
        {
            foreach (var shown in _canvases.Values)
            {
                shown.Canvas.MonitorChanged -= OnMonitorChanged;
                shown.Canvas.Dispose();
            }

            _canvases.Clear();
        }
    }

    private sealed class Answer(Guid id, ScreenPicture picture)
    {
        public Guid Id => id;

        public ScreenPicture Picture => picture;

        public bool HasEnded { get; set; }

        /// <summary>Its overlay was opened.</summary>
        public bool IsReady { get; set; }
    }

    /// <summary>A removed drawing on its way out, with the pen where it was.</summary>
    private sealed record Leaving(StageItem Item, TimeSpan SinceStart, Fade Fade);

    private sealed class Shown(IStageCanvas canvas)
    {
        public IStageCanvas Canvas => canvas;

        /// <summary>What it shows, or null when that has to be painted again.</summary>
        public IReadOnlyList<InkedItem>? Items { get; set; } = [];

        public bool IsVisible { get; set; }

        public TimeSpan? TryAgainAt { get; set; }
    }
}
