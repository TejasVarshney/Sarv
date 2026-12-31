using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;
using Sarv.Windows;

namespace Sarv.Overlay;

/// <summary>A drawing whose spot on the page is to be followed.</summary>
/// <param name="Picture">The picture the drawing was made on.</param>
/// <param name="Spot">What the drawing marks, in screen pixels of the picture.</param>
/// <param name="IsActive">False while its window is out of sight, so that nothing has to be read for it.</param>
internal sealed record Followed(Guid Id, Guid Answer, ScreenPicture Picture, Home Home, RectD Spot, bool IsActive);

/// <summary>
/// Compares pictures of the screen, on the PC and in memory only, to find where the spots of drawings have scrolled to.
/// It starts from the picture the student asked with, because the page may move while the AI thinks, and it reads
/// nothing while there is nothing to follow.
/// </summary>
internal sealed class PageFollower : IDisposable
{
    private const int SideMargin = 160;
    private const int TallestGroup = 600;

    /// <summary>A little of what is around a drawing helps to know its spot, because our own ink hides part of that.</summary>
    private const int Surroundings = 14;
    private const int SameLevels = 10;
    private const double StillKnown = 0.9;

    private static readonly TimeSpan BetweenSearches = TimeSpan.FromMilliseconds(200);

    // How far the pictures of the screen may be behind Windows' word on where a window is.
    private static readonly TimeSpan Lag = TimeSpan.FromMilliseconds(35);
    private static readonly TimeSpan BeforeReopening = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan CalmAfter = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CalmPause = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan PatienceWhileAnswering = TimeSpan.FromMilliseconds(20);

    private readonly Func<MonitorInfo, IFrameSource> _open;
    private readonly IWindowTracker _windows;
    private readonly TimeProvider _time;
    private readonly InkMask _ink;
    private readonly AutoResetEvent _wake = new(false);

    private readonly object _gate = new();
    private readonly Dictionary<Guid, Follow?> _found = [];
    private readonly Dictionary<string, CapturedFrame> _latest = [];
    private IReadOnlyList<MonitorInfo> _monitors = [];
    private IReadOnlyCollection<string> _answering = [];
    private IReadOnlyList<Followed> _wanted = [];
    private bool _stopping;

    // Only the thread that calls Step uses these.
    private readonly Dictionary<string, View> _views = [];
    private readonly List<Group> _groups = [];
    private readonly Dictionary<long, Movement> _movements = [];
    private TimeSpan _movedAt;
    private Thread? _thread;

    public PageFollower(Func<MonitorInfo, IFrameSource> open, IWindowTracker windows, TimeProvider time, InkMask ink) =>
        (_open, _windows, _time, _ink) = (open, windows, time, ink);

    /// <summary>A spot was found somewhere else, was lost, or was looked for the first time. Comes on the follower's thread.</summary>
    public event Action? Moved;

    /// <summary>How often a page was searched, for tests.</summary>
    internal int Searches { get; private set; }

    private TimeSpan Now => _time.GetElapsedTime(0);

    /// <summary>Follows on a thread of its own until it is disposed.</summary>
    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Sarv page following", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <param name="answering">Names of the monitors an answer is still coming for. They are read before anything is drawn.</param>
    /// <param name="drawings">Every drawing there is, also those that need no reading now.</param>
    public void Want(IReadOnlyList<MonitorInfo> monitors, IReadOnlyCollection<string> answering, IReadOnlyList<Followed> drawings)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_monitors, monitors) && _answering.SequenceEqual(answering) && _wanted.SequenceEqual(drawings))
            {
                return;
            }

            (_monitors, _answering, _wanted) = (monitors, answering, drawings);
        }

        _wake.Set();
    }

    /// <summary>
    /// Whether the drawing's spot has been looked for, and where it was. The place is null when the page cannot be
    /// followed, for want of a picture to start from.
    /// </summary>
    public (bool IsKnown, Follow? Follow) Find(Guid drawing)
    {
        lock (_gate)
        {
            return _found.TryGetValue(drawing, out var follow) ? (true, follow) : (false, null);
        }
    }

    /// <summary>Whether this area looks now as it did in the picture, in the same window at the same place.</summary>
    public bool IsUnmoved(ScreenPicture picture, RectD area)
    {
        const int around = 24, enough = 40;
        const double same = 0.9;
        var centre = new Pt(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        var before = picture.Windows.FirstOrDefault(w => !w.Minimised && w.Bounds.Contains(centre));
        var id = _windows.WindowAt(centre);
        if (id != before?.Id || (id is { } window && _windows.Where(window)?.Bounds != before!.Bounds))
        {
            return false;
        }

        CapturedFrame? frame;
        lock (_gate)
        {
            frame = _latest.GetValueOrDefault(picture.Monitor.DeviceName);
        }

        if (frame is null || !HasPicture(picture) || (frame.Width, frame.Height) != (picture.Grey.Width, picture.Grey.Height))
        {
            return false;
        }

        var shown = area.Inflate(around).Intersect(before?.Bounds ?? picture.Monitor.Bounds).Intersect(picture.Monitor.Bounds);
        var crop = new Crop((int)shown.Width, (int)shown.Height);
        var (left, top) = ((int)shown.X, (int)shown.Y);
        crop.Read(frame, left, top, picture.Monitor.Bounds, []);
        _ink.Mark(crop.Grey, crop.Ignore, left, top, crop.Width, crop.Height, frame.ComposedAt);
        int looked = 0, alike = 0, detailed = 0, detailedAlike = 0;
        for (var y = 1; y < crop.Height; y++)
        {
            for (var x = 1; x < crop.Width; x++)
            {
                var at = (y * crop.Width) + x;
                if (crop.Ignore[at])
                {
                    continue;
                }

                var then = ((y + top - (int)picture.Monitor.Bounds.Y) * picture.Grey.Width) + x + left - (int)picture.Monitor.Bounds.X;
                var pixel = picture.Grey.Pixels[then];
                var isAlike = Math.Abs(crop.Grey[at] - pixel) <= SameLevels;
                looked++;
                alike += isAlike ? 1 : 0;

                // Paper looks like paper wherever the page is, so only what stands out can tell.
                if (Math.Abs(pixel - picture.Grey.Pixels[then - 1]) > SameLevels || Math.Abs(pixel - picture.Grey.Pixels[then - picture.Grey.Width]) > SameLevels)
                {
                    detailed++;
                    detailedAlike += isAlike ? 1 : 0;
                }
            }
        }

        return looked > 0 && alike >= looked * same && (detailed < enough || detailedAlike >= detailed * same);
    }

    /// <summary>Where a window is has changed. This only ends a pause.</summary>
    public void Wake() => _wake.Set();

    public void Dispose()
    {
        lock (_gate)
        {
            _stopping = true;
        }

        _wake.Set();
        if (_thread is { } thread && thread != Thread.CurrentThread)
        {
            thread.Join();
        }

        CloseViews(_ => true);
    }

    /// <summary>One round: reads what is needed, looks for every spot that may have moved, and says how long to pause.</summary>
    /// <param name="patience">How long to wait for a new picture of the screen.</param>
    internal TimeSpan Step(TimeSpan patience)
    {
        IReadOnlyList<MonitorInfo> monitors;
        IReadOnlyCollection<string> answering;
        IReadOnlyList<Followed> wanted;
        lock (_gate)
        {
            (monitors, answering, wanted) = (_monitors, _answering, _wanted);
        }

        var needed = monitors.Where(m => answering.Contains(m.DeviceName) || wanted.Any(d => d.IsActive && MonitorOf(d.Home, monitors) == m)).ToList();
        CloseViews(name => !needed.Exists(m => m.DeviceName == name));
        Forget(wanted);
        if (needed.Count == 0)
        {
            _movements.Clear();
            return Timeout.InfiniteTimeSpan;
        }

        var isNew = wanted.Any(d => !Find(d.Id).IsKnown);
        foreach (var monitor in needed)
        {
            Read(monitor, isNew ? TimeSpan.Zero : patience / needed.Count);
        }

        // After reading, so that a window that stands where it stood does so in the picture as well.
        var all = _windows.All();
        NoteMovements(all);
        var changed = false;
        foreach (var drawing in wanted.Where(d => d.IsActive && !Find(d.Id).IsKnown))
        {
            changed |= Take(drawing, monitors, all);
        }

        TimeSpan? next = null;
        foreach (var group in _groups.Where(g => wanted.Any(d => d.IsActive && g.Drawings.Contains(d.Id))).ToList())
        {
            changed |= Look(group, monitors, all, ref next);
        }

        var now = Now;
        if (changed)
        {
            _movedAt = now;
            Moved?.Invoke();
        }

        // Films and carets change the screen all day. Once the pages stand still, a few looks in a second are enough.
        var pause = _views.Values.All(v => v.Latest is null) || (now - _movedAt > CalmAfter && !isNew) ? CalmPause : TimeSpan.Zero;
        return next is { } due && due - now < pause ? due - now : pause;
    }

    private static bool HasPicture(ScreenPicture picture) =>
        picture.Grey.Width == (int)picture.Monitor.Bounds.Width && picture.Grey.Height == (int)picture.Monitor.Bounds.Height
        && picture.Grey.Pixels.Length == picture.Grey.Width * picture.Grey.Height;

    [SuppressMessage("Design", "CA1031", Justification = "Without following, drawings still go with their windows. The program must not end.")]
    private void Run()
    {
        while (true)
        {
            TimeSpan patience;
            lock (_gate)
            {
                if (_stopping)
                {
                    return;
                }

                patience = _answering.Count > 0 ? PatienceWhileAnswering : Patience;
            }

            TimeSpan pause;
            try
            {
                pause = Step(patience);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Trace.TraceError($"Following the page failed: {e}");
                pause = BeforeReopening;
            }

            if (pause != TimeSpan.Zero)
            {
                _wake.WaitOne(pause > TimeSpan.Zero || pause == Timeout.InfiniteTimeSpan ? pause : TimeSpan.Zero);
            }
        }
    }

    private MonitorInfo? MonitorOf(Home home, IReadOnlyList<MonitorInfo> monitors) => home.WindowId is { } id
        ? _windows.Where(id) is { Minimised: false } window ? StageLogic.MonitorOf(window.Bounds, monitors) : null
        : monitors.FirstOrDefault(m => m.DeviceName == home.Monitor.DeviceName);

    private void CloseViews(Predicate<string> which)
    {
        foreach (var name in _views.Keys.Where(k => which(k)).ToList())
        {
            _views[name].Source?.Dispose();
            _views.Remove(name);
            SetLatest(name, null);
        }
    }

    private void SetLatest(string monitor, CapturedFrame? frame)
    {
        lock (_gate)
        {
            if (frame is null)
            {
                _latest.Remove(monitor);
            }
            else
            {
                _latest[monitor] = frame;
            }
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "Any failure to read the screen means the same: try again later.")]
    private void Read(MonitorInfo monitor, TimeSpan patience)
    {
        if (!_views.TryGetValue(monitor.DeviceName, out var view))
        {
            _views[monitor.DeviceName] = view = new();
        }

        if (view.Monitor != monitor)
        {
            // Another size or place: the old pictures no longer fit.
            view.Source?.Dispose();
            (view.Monitor, view.Source, view.Latest, view.OpenAt) = (monitor, null, null, default);
        }

        try
        {
            if (view.Source is null)
            {
                if (Now < view.OpenAt)
                {
                    return;
                }

                view.Source = _open(monitor);
            }

            switch (view.Source.TryNext(patience, out var frame))
            {
                case FrameStatus.Ok:
                    (view.Latest, view.UnchangedAt) = (frame, null);
                    SetLatest(monitor.DeviceName, frame);
                    return;
                case FrameStatus.NoChange:
                    view.UnchangedAt = Now;
                    return;
                default:
                    break;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"The screen cannot be read now: {e.Message}");
        }

        view.Source?.Dispose();
        (view.Source, view.Latest, view.OpenAt) = (null, null, Now + BeforeReopening);
        SetLatest(monitor.DeviceName, null);
    }

    private void NoteMovements(IReadOnlyList<WindowPlace> all)
    {
        var now = Now;
        foreach (var window in all)
        {
            if (!_movements.TryGetValue(window.Id, out var before))
            {
                _movements[window.Id] = new(window.Bounds, now, null);
            }
            else if (before.Bounds != window.Bounds)
            {
                _movements[window.Id] = before with { Bounds = window.Bounds, At = now };
            }
        }

        foreach (var closed in _movements.Keys.Except(all.Select(w => w.Id)).ToList())
        {
            _movements.Remove(closed);
        }
    }

    /// <summary>Lets go of drawings that are gone.</summary>
    private void Forget(IReadOnlyList<Followed> wanted)
    {
        var there = wanted.Select(d => d.Id).ToHashSet();
        foreach (var group in _groups)
        {
            group.Drawings.RemoveAll(d => !there.Contains(d));
        }

        _groups.RemoveAll(g => g.Drawings.Count == 0);
        lock (_gate)
        {
            foreach (var gone in _found.Keys.Where(k => !there.Contains(k)).ToList())
            {
                _found.Remove(gone);
            }
        }
    }

    /// <summary>Begins to follow a drawing, together with others of its answer that are near.</summary>
    /// <returns>False when there is no picture to look at yet.</returns>
    private bool Take(Followed drawing, IReadOnlyList<MonitorInfo> monitors, IReadOnlyList<WindowPlace> all)
    {
        if (!HasPicture(drawing.Picture))
        {
            return Publish([drawing.Id], null);
        }

        TimeSpan? next = null;
        var near = _groups.Find(g => g.Answer == drawing.Answer && g.Home == drawing.Home && Around(g.Bounds, drawing.Spot).Height <= TallestGroup);
        if (near is not null)
        {
            var joined = new Group(drawing, Around(near.Bounds, drawing.Spot), [.. near.Drawings, drawing.Id]);
            if (!Look(joined, monitors, all, ref next, silent: true))
            {
                return false;
            }

            if (joined.Follow!.Value.State != FollowState.Lost || near.Follow is not { State: not FollowState.Lost })
            {
                _groups[_groups.IndexOf(near)] = joined;
                return Publish(joined.Drawings, joined.Follow);
            }
        }

        var alone = new Group(drawing, drawing.Spot, [drawing.Id]);
        if (!Look(alone, monitors, all, ref next, silent: true))
        {
            return false;
        }

        // After a long way the page has nothing in common with the picture any more. Those who went along know where it is.
        if (alone.Follow!.Value.State == FollowState.Lost
            && _groups.Find(g => g.Home == drawing.Home && g.Answer == drawing.Answer && g.Follow is { State: not FollowState.Lost } f
                && (Math.Abs(f.Offset.Y) > g.Region.Height * StillKnown || Math.Abs(f.Offset.X) > g.Region.Width * StillKnown)) is { } known)
        {
            known.Drawings.Add(drawing.Id);
            return Publish([drawing.Id], known.Follow);
        }

        _groups.Add(alone);
        return Publish(alone.Drawings, alone.Follow);
    }

    private bool Publish(IReadOnlyList<Guid> drawings, Follow? follow)
    {
        lock (_gate)
        {
            foreach (var drawing in drawings)
            {
                _found[drawing] = follow;
            }
        }

        return true;
    }

    /// <summary>Looks for a group's spot in the latest picture, unless nothing can have changed or it has to wait.</summary>
    /// <param name="next">When to look again, if it has to wait.</param>
    /// <param name="silent">Only for the group itself. The result then says whether there was a picture to look at.</param>
    private bool Look(Group group, IReadOnlyList<MonitorInfo> monitors, IReadOnlyList<WindowPlace> all, ref TimeSpan? next, bool silent = false)
    {
        var id = group.Home.WindowId;
        var monitor = MonitorOf(group.Home, monitors);
        if (monitor is null || !_views.TryGetValue(monitor.DeviceName, out var view) || view.Latest is not { } frame)
        {
            return false;
        }

        var now = Now;
        TimeSpan? movedAt = null;
        var window = monitor.Bounds;
        if (id is { } own)
        {
            if (!_movements.TryGetValue(own, out var movement))
            {
                return false;
            }

            // Between the picture of the question and the first look nobody watched.
            window = movement.Bounds;
            movedAt = movement.At ?? (window != group.Home.Then ? movement.FirstSeen : null);
        }

        if (window != group.Window)
        {
            (group.Window, group.IsStale) = (window, true);
        }

        if (group.Seen != frame)
        {
            group.IsStale = true;
        }

        if (!group.IsStale)
        {
            return false;
        }

        if (movedAt is { } moved && frame.ComposedAt < moved + Lag && !(view.UnchangedAt >= moved + Lag))
        {
            Again(moved + Lag, ref next);
            return false;
        }

        if (group.Follow is { State: FollowState.Lost } && now < group.SearchedAt + BetweenSearches)
        {
            Again(group.SearchedAt + BetweenSearches, ref next);
            return false;
        }

        (group.Seen, group.IsStale) = (frame, false);
        var covering = id is null ? all.Where(w => !w.Minimised) : all.TakeWhile(w => w.Id != id).Where(w => !w.Minimised);
        var scale = monitor.Scale / group.Home.Monitor.Scale;
        var found = Search(group, frame, monitor, window, [.. covering.Select(w => w.Bounds)], scale);
        if (found is not { } follow || (!silent && follow == group.Follow))
        {
            return false;
        }

        group.Follow = follow;
        return silent || Publish(group.Drawings, follow);

        static void Again(TimeSpan at, ref TimeSpan? next) => next = next is { } sooner && sooner < at ? sooner : at;
    }

    /// <summary>Null when the followed part of the page looks as it did the last time.</summary>
    private Follow? Search(Group group, CapturedFrame frame, MonitorInfo monitor, RectD window, IReadOnlyList<RectD> covering, double scale)
    {
        if (group.Track?.Scale != scale)
        {
            group.Track = scale == 1 ? group.Original : null;
            group.Unread();
        }

        var left = (int)Math.Round(window.X + ((group.Region.X - group.Home.Then.X) * scale));
        var top = (int)Math.Round(window.Y + ((group.Region.Y - group.Home.Then.Y) * scale));
        var crop = group.NextCrop((int)Math.Round(group.Region.Width * scale), (int)Math.Round(group.Region.Height * scale));
        crop.Read(frame, left, top, window.Intersect(monitor.Bounds), covering);
        _ink.Mark(crop.Grey, crop.Ignore, left, top, crop.Width, crop.Height, frame.ComposedAt);
        if (group.Follow is { State: not FollowState.Lost } && group.LastCrop is { } last && crop.IsLike(last))
        {
            return null;
        }

        Searches++;
        group.SearchedAt = Now;
        group.KeepCrop();
        var offset = group.Follow?.Offset ?? default;
        if (group.Track is null)
        {
            if (Rescaled(group, crop, offset, scale) is not { } track)
            {
                return new(offset, FollowState.Lost);
            }

            group.Track = track;
            return new(track.From, FollowState.Following);
        }

        // ScrollFollower keeps the pixels it is given, so they must not be used again.
        var state = group.Track.Follower.Update(new((byte[])crop.Grey.Clone(), crop.Width, crop.Height, crop.Ignore));
        var moved = group.Track.Follower.Offset;
        return new(new(group.Track.From.X + (moved.X / scale), group.Track.From.Y + (moved.Y / scale)), state);
    }

    /// <summary>
    /// On a monitor with another scale the page is drawn anew, larger or smaller, and cannot be compared pixel by pixel.
    /// The spot should be where it was, scaled. Only if it looks alike there is it followed on from the new picture.
    /// </summary>
    private static Track? Rescaled(Group group, Crop crop, Pt offset, double scale)
    {
        const int around = 16, samples = 20_000;
        const double alike = 0.5;
        var spot = group.Bounds.Inflate(around).Intersect(group.Region);
        var (width, height) = ((int)(spot.Width * scale), (int)(spot.Height * scale));
        var step = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((double)width * height / samples)));
        var reach = (int)Math.Ceiling(5 * Math.Max(1, scale));
        var (left, top) = ((spot.X - group.Region.X + offset.X) * scale, (spot.Y - group.Region.Y + offset.Y) * scale);

        // As it would look at this scale.
        var expected = new List<(int X, int Y, double Value)>();
        for (var y = 0; y < height; y += step)
        {
            for (var x = 0; x < width; x += step)
            {
                expected.Add((x, y, group.First.Between(spot.X - group.Region.X + ((x + 0.5) / scale) - 0.5, spot.Y - group.Region.Y + ((y + 0.5) / scale) - 0.5)));
            }
        }

        var (best, bestX, bestY) = (0.0, 0, 0);
        for (var dy = -reach; dy <= reach; dy++)
        {
            for (var dx = -reach; dx <= reach; dx++)
            {
                var likeness = Likeness((int)Math.Round(left) + dx, (int)Math.Round(top) + dy);
                if (likeness > best)
                {
                    (best, bestX, bestY) = (likeness, dx, dy);
                }
            }
        }

        if (best < alike)
        {
            return null;
        }

        var from = new Pt(offset.X + (bestX / scale), offset.Y + (bestY / scale));
        var there = new RectD(
            (group.Bounds.X - group.Region.X + from.X) * scale, (group.Bounds.Y - group.Region.Y + from.Y) * scale,
            group.Bounds.Width * scale, group.Bounds.Height * scale).Inflate(Surroundings * scale);
        return new(scale, new(new((byte[])crop.Grey.Clone(), crop.Width, crop.Height, (bool[])crop.Ignore.Clone()), there), from);

        double Likeness(int atX, int atY)
        {
            double n = 0, sumA = 0, sumB = 0, squareA = 0, squareB = 0, product = 0;
            foreach (var (x, y, a) in expected)
            {
                var (px, py) = (atX + x, atY + y);
                if (px < 0 || py < 0 || px >= crop.Width || py >= crop.Height || crop.Ignore[(py * crop.Width) + px])
                {
                    continue;
                }

                double b = crop.Grey[(py * crop.Width) + px];
                n++;
                sumA += a;
                sumB += b;
                squareA += a * a;
                squareB += b * b;
                product += a * b;
            }

            var (spreadA, spreadB) = ((n * squareA) - (sumA * sumA), (n * squareB) - (sumB * sumB));
            return n * 2 >= expected.Count && spreadA > 0 && spreadB > 0 ? ((n * product) - (sumA * sumB)) / Math.Sqrt(spreadA * spreadB) : 0;
        }
    }

    private static RectD Around(RectD a, RectD b)
    {
        var (left, top) = (Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
        return new(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
    }

    /// <param name="At">When it was first seen at this place, or null when it has not moved since it was first seen at all.</param>
    private sealed record Movement(RectD Bounds, TimeSpan FirstSeen, TimeSpan? At);

    /// <summary>What is read of one monitor.</summary>
    private sealed class View
    {
        public MonitorInfo? Monitor { get; set; }

        public IFrameSource? Source { get; set; }

        public CapturedFrame? Latest { get; set; }

        /// <summary>When Windows last said that the screen still looks like the latest picture.</summary>
        public TimeSpan? UnchangedAt { get; set; }

        public TimeSpan OpenAt { get; set; }
    }

    /// <param name="Scale">Of the monitor, against the one in the picture.</param>
    /// <param name="From">How far the page had moved when this follower began, in the picture's pixels.</param>
    private sealed record Track(double Scale, ScrollFollower Follower, Pt From);

    /// <summary>Drawings of one answer in one window that move together.</summary>
    private sealed class Group
    {
        private Crop? _spare;

        public Group(Followed drawing, RectD bounds, List<Guid> drawings)
        {
            (Answer, Home, Bounds, Drawings) = (drawing.Answer, drawing.Home, bounds, drawings);
            var picture = drawing.Picture;
            var seen = Home.Then.Intersect(picture.Monitor.Bounds);
            var left = Math.Floor(Math.Max(seen.X, bounds.X - SideMargin));
            var right = Math.Ceiling(Math.Min(seen.Right, bounds.Right + SideMargin));
            Region = new(left, seen.Y, Math.Max(1, right - left), seen.Height);
            var covering = picture.Windows.TakeWhile(w => w.Id != Home.WindowId).Where(w => !w.Minimised).Select(w => w.Bounds).ToList();
            First = new((int)Region.Width, (int)Region.Height);
            First.Read(picture.Grey, (int)(Region.X - picture.Monitor.Bounds.X), (int)(Region.Y - picture.Monitor.Bounds.Y), covering, Region);
            Original = new(1, new(new(First.Grey, First.Width, First.Height, First.Ignore), new RectD(bounds.X - Region.X, bounds.Y - Region.Y, bounds.Width, bounds.Height).Inflate(Surroundings)), default);
        }

        public Guid Answer { get; }

        public Home Home { get; }

        public RectD Bounds { get; }

        public List<Guid> Drawings { get; }

        /// <summary>The part of the window that is compared, in screen pixels of the picture.</summary>
        public RectD Region { get; }

        /// <summary>That part as it was in the picture.</summary>
        public Crop First { get; }

        public Track Original { get; }

        public Track? Track { get; set; }

        public Follow? Follow { get; set; }

        /// <summary>Where the window was at the last look.</summary>
        public RectD Window { get; set; }

        public CapturedFrame? Seen { get; set; }

        /// <summary>There is something it has not looked at yet.</summary>
        public bool IsStale { get; set; } = true;

        public TimeSpan SearchedAt { get; set; }

        public Crop? LastCrop { get; private set; }

        /// <summary>Two take turns, so that following needs no new memory.</summary>
        public Crop NextCrop(int width, int height)
        {
            if (_spare is null || (_spare.Width, _spare.Height) != (width, height))
            {
                _spare = new(width, height);
            }

            return _spare;
        }

        public void KeepCrop() => (LastCrop, _spare) = (_spare, LastCrop);

        public void Unread() => LastCrop = null;
    }

    /// <summary>A part of a picture in brightness, with marks for what says nothing about the page.</summary>
    private sealed class Crop(int width, int height)
    {
        public int Width => width;

        public int Height => height;

        public byte[] Grey { get; } = new byte[width * height];

        public bool[] Ignore { get; } = new bool[width * height];

        /// <param name="left">Where it begins on the screen. It may begin outside the picture.</param>
        /// <param name="visible">Pixels outside this are ignored.</param>
        /// <param name="covering">Pixels in these are ignored too.</param>
        public void Read(CapturedFrame frame, int left, int top, RectD visible, IReadOnlyList<RectD> covering)
        {
            Array.Fill(Ignore, true);
            var (offX, offY) = (left - (int)frame.Monitor.Bounds.X, top - (int)frame.Monitor.Bounds.Y);
            var fromX = Math.Max(0, Math.Max(-offX, (int)visible.X - left));
            var toX = Math.Min(width, Math.Min(frame.Width - offX, (int)visible.Right - left));
            var toY = Math.Min(height, Math.Min(frame.Height - offY, (int)visible.Bottom - top));
            for (var y = Math.Max(0, Math.Max(-offY, (int)visible.Y - top)); y < toY && fromX < toX; y++)
            {
                var from = frame.Bgra.AsSpan(((y + offY) * frame.Stride) + ((fromX + offX) * 4), (toX - fromX) * 4);
                var to = Grey.AsSpan((y * width) + fromX, toX - fromX);
                for (var i = 0; i < to.Length; i++)
                {
                    to[i] = (byte)(((from[i * 4] * 29) + (from[(i * 4) + 1] * 150) + (from[(i * 4) + 2] * 77)) >> 8);
                }

                Array.Fill(Ignore, false, (y * width) + fromX, toX - fromX);
            }

            Cover(covering, left, top);
        }

        /// <param name="region">Where it is on the screen.</param>
        public void Read(GrayFrame from, int left, int top, IReadOnlyList<RectD> covering, RectD region)
        {
            for (var y = 0; y < height; y++)
            {
                Array.Copy(from.Pixels, ((y + top) * from.Width) + left, Grey, y * width, width);
            }

            Cover(covering, (int)region.X, (int)region.Y);
        }

        /// <summary>Whether nothing changed where both show the page.</summary>
        public bool IsLike(Crop other)
        {
            if ((other.Width, other.Height) != (width, height))
            {
                return false;
            }

            for (var y = 0; y < height; y++)
            {
                var a = Grey.AsSpan(y * width, width);
                var b = other.Grey.AsSpan(y * width, width);
                if (a.SequenceEqual(b))
                {
                    continue;
                }

                for (var x = 0; x < width; x++)
                {
                    if (Math.Abs(a[x] - b[x]) > SameLevels && !Ignore[(y * width) + x] && !other.Ignore[(y * width) + x])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>The brightness between pixels.</summary>
        public double Between(double x, double y)
        {
            var (left, top) = ((int)Math.Clamp(x, 0, width - 2), (int)Math.Clamp(y, 0, height - 2));
            var (partX, partY) = (Math.Clamp(x - left, 0, 1), Math.Clamp(y - top, 0, 1));
            var at = (top * width) + left;
            return (((Grey[at] * (1 - partX)) + (Grey[at + 1] * partX)) * (1 - partY))
                + (((Grey[at + width] * (1 - partX)) + (Grey[at + width + 1] * partX)) * partY);
        }

        private void Cover(IReadOnlyList<RectD> covering, int left, int top)
        {
            foreach (var window in covering)
            {
                var fromX = Math.Max(0, (int)window.X - left);
                var toX = Math.Min(width, (int)window.Right - left);
                for (var y = Math.Max(0, (int)window.Y - top); y < Math.Min(height, (int)window.Bottom - top) && fromX < toX; y++)
                {
                    Array.Fill(Ignore, true, (y * width) + fromX, toX - fromX);
                }
            }
        }
    }
}
