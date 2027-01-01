using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Sarv.Windows.Seeing;

/// <summary>Looks for password fields that can be seen on a monitor.</summary>
internal interface IPasswordFields
{
    /// <summary>Begins to look. It does not wait.</summary>
    IPasswordSearch Search(MonitorInfo monitor);
}

internal interface IPasswordSearch
{
    /// <summary>What was found so far, in screen pixels.</summary>
    IReadOnlyList<RectD> Places { get; }

    /// <summary>Whether every window could be looked at, once that is known.</summary>
    Task<bool> Done { get; }
}

/// <summary>
/// Asks the programs whose windows can be seen, all at once, so that one that hangs holds up nobody else. The field that
/// has the keyboard is asked for on its own, because that is quick and most likely the one that matters.
/// </summary>
internal sealed class PasswordFields(IWindowTracker windows) : IPasswordFields
{
    /// <summary>For one that never ends. Whoever needs the picture waits much shorter.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();
    private readonly Questions _focused = new((automation, finds) => LookAtFocused(automation, windows, finds));
    private readonly Dictionary<long, Questions> _byWindow = [];

    public IPasswordSearch Search(MonitorInfo monitor)
    {
        var all = windows.All();
        lock (_gate)
        {
            foreach (var closed in _byWindow.Keys.Except(all.Select(w => w.Id)).ToList())
            {
                _byWindow.Remove(closed);
            }

            return new Together([_focused.Ask(), .. all.Where(w => MayBeInPicture(w.Id, monitor.Bounds)).Select(w => For(w.Id).Ask())]);
        }
    }

    private static bool LookAtFocused(IUIAutomation2 automation, IWindowTracker windows, Finds finds)
    {
        var focused = automation.GetFocusedElementBuildCache(Wanted(automation));
        if (focused?.CachedIsPassword == true && Automation.ToRect(focused.CachedBoundingRectangle) is var place
            && !windows.IsUnderOurs((nint)PInvoke.GetForegroundWindow(), place))
        {
            finds.Add(place);
        }

        return true;
    }

    private static IUIAutomationCacheRequest Wanted(IUIAutomation2 automation)
    {
        var wanted = automation.CreateCacheRequest();
        wanted.AddProperty(UIA_PROPERTY_ID.UIA_IsPasswordPropertyId);
        wanted.AddProperty(UIA_PROPERTY_ID.UIA_BoundingRectanglePropertyId);
        return wanted;
    }

    private Questions For(long window)
    {
        if (!_byWindow.TryGetValue(window, out var questions))
        {
            _byWindow[window] = questions = new((automation, finds) => LookAt(automation, window, finds));
        }

        return questions;
    }

    private bool LookAt(IUIAutomation2 automation, long window, Finds finds)
    {
        try
        {
            var isPassword = automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_IsPasswordPropertyId, true);
            var fields = automation.ElementFromHandle((HWND)(nint)window).FindAllBuildCache(TreeScope.TreeScope_Descendants, isPassword, Wanted(automation));
            for (var i = 0; i < (fields?.Length ?? 0) && windows.Where(window) is { } now; i++)
            {
                // Programs disagree on whether a field that is half scrolled away is still in sight, so that is not asked.
                var place = Automation.ToRect(fields!.GetElement(i).CachedBoundingRectangle).Intersect(now.Bounds);
                if (MayBeInPicture(window, place))
                {
                    finds.Add(place);
                }
            }

            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException && windows.Where(window) is null or { Minimised: true })
        {
            // It was closed or put away meanwhile.
            return true;
        }
    }

    /// <summary>Counts only the windows above that surely hide it.</summary>
    private bool MayBeInPicture(long id, RectD area) =>
        !windows.IsUnderOurs(id, area) && new WindowOrder([.. windows.All()
            .Where(w => w.Id == id || !WindowTracker.MayShowBelow(w.Id))
            .Select(w => new ListedWindow(w.Id, w.Bounds) { IsMinimised = w.Minimised })]).VisibleShare(id, area) > 0;

    /// <summary>
    /// One question to one program, asked again and again. While an answer is awaited, the next question waits, and all who
    /// ask meanwhile share that one: it begins after they asked, so its answer is new enough for them.
    /// </summary>
    private sealed class Questions(Func<IUIAutomation2, Finds, bool> ask)
    {
        private readonly object _gate = new();
        private readonly Automation _automation = new();
        private Finds? _asked;
        private Finds? _next;

        public Finds Ask()
        {
            lock (_gate)
            {
                if (_asked is null)
                {
                    return Begin(new());
                }

                // What the open question finds counts too: an old place is better than none.
                return _next ??= new() { Before = _asked };
            }
        }

        private Finds Begin(Finds finds)
        {
            _asked = finds;
            _ = AskAsync(finds);
            return finds;
        }

        private async Task AskAsync(Finds finds)
        {
            var complete = await _automation.AskAsync(automation => ask(automation, finds), false, Longest, default).ConfigureAwait(false);
            lock (_gate)
            {
                _asked = null;
                if (_next is { } next)
                {
                    _next = null;
                    next.TakeOver();
                    Begin(next);
                }
            }

            finds.End(complete);
        }
    }

    private sealed class Finds : IPasswordSearch
    {
        private readonly List<RectD> _places = [];
        private readonly TaskCompletionSource<bool> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Finds? _before;

        public Finds? Before
        {
            init => _before = value;
        }

        public Task<bool> Done => _done.Task;

        public IReadOnlyList<RectD> Places
        {
            get
            {
                lock (_places)
                {
                    return [.. _places, .. _before?.Places ?? []];
                }
            }
        }

        public void Add(RectD place)
        {
            lock (_places)
            {
                _places.Add(place);
            }
        }

        public void End(bool complete) => _done.TrySetResult(complete);

        /// <summary>Keeps what the question before found, but not that question, or they would all stay in memory.</summary>
        public void TakeOver()
        {
            lock (_places)
            {
                _places.AddRange(_before?.Places ?? []);
                _before = null;
            }
        }
    }

    private sealed class Together(IReadOnlyList<Finds> parts) : IPasswordSearch
    {
        public IReadOnlyList<RectD> Places => [.. parts.SelectMany(p => p.Places)];

        public Task<bool> Done { get; } = AllAsync(parts);

        private static async Task<bool> AllAsync(IReadOnlyList<Finds> parts) =>
            (await Task.WhenAll(parts.Select(p => p.Done)).ConfigureAwait(false)).All(complete => complete);
    }
}
