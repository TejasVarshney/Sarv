using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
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
/// Asks the programs whose windows can be seen. The field that has the keyboard is asked for on its own, because that is
/// quick and most likely the one that matters.
/// </summary>
internal sealed class PasswordFields(IWindowTracker windows) : IPasswordFields
{
    /// <summary>For one that never ends. Whoever needs the picture waits much shorter.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();
    private readonly Automation _focused = new();
    private readonly Automation _all = new();
    private MonitorInfo? _monitor;
    private Finds? _running;

    public IPasswordSearch Search(MonitorInfo monitor)
    {
        lock (_gate)
        {
            var mine = new Finds();
            var focused = _focused.AskAsync(automation => LookAtFocused(automation, mine), false, Longest, default);
            if (_running is not { Done.IsCompleted: false } || _monitor != monitor)
            {
                var all = new Finds();
                all.Done = _all.AskAsync(automation => LookAtAll(automation, monitor, all), false, Longest, default);
                (_running, _monitor) = (all, monitor);
            }

            mine.Other = _running;
            mine.Done = Both(focused, _running.Done);
            return mine;
        }
    }

    private static async Task<bool> Both(Task<bool> one, Task<bool> other) => await one.ConfigureAwait(false) & await other.ConfigureAwait(false);

    private static bool LookAtFocused(IUIAutomation2 automation, Finds finds)
    {
        var focused = automation.GetFocusedElementBuildCache(Wanted(automation));
        if (focused?.CachedIsPassword == true)
        {
            finds.Add(Automation.ToRect(focused.CachedBoundingRectangle));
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

    private bool LookAtAll(IUIAutomation2 automation, MonitorInfo monitor, Finds finds)
    {
        var isPassword = automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_IsPasswordPropertyId, true);
        var wanted = Wanted(automation);
        var everything = true;
        foreach (var window in windows.All().Where(w => MayBeInPicture(w.Id, monitor.Bounds)))
        {
            try
            {
                var fields = automation.ElementFromHandle((HWND)(nint)window.Id).FindAllBuildCache(TreeScope.TreeScope_Descendants, isPassword, wanted);
                for (var i = 0; i < (fields?.Length ?? 0); i++)
                {
                    // Programs disagree on whether a field that is half scrolled away is still in sight, so that is not asked.
                    var place = Automation.ToRect(fields!.GetElement(i).CachedBoundingRectangle).Intersect(window.Bounds);
                    if (MayBeInPicture(window.Id, place))
                    {
                        finds.Add(place);
                    }
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException && windows.Where(window.Id) is null or { Minimised: true })
            {
                // It was closed or put away meanwhile.
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Automation.Log(e);
                everything = false;
            }
        }

        return everything;
    }

    /// <summary>Counts only the windows above that surely hide it.</summary>
    private bool MayBeInPicture(long id, RectD area) =>
        new WindowOrder([.. windows.All()
            .Where(w => w.Id == id || !WindowTracker.MayShowBelow(w.Id))
            .Select(w => new ListedWindow(w.Id, w.Bounds) { IsMinimised = w.Minimised })]).VisibleShare(id, area) > 0;

    private sealed class Finds : IPasswordSearch
    {
        private readonly List<RectD> _places = [];

        public Finds? Other { get; set; }

        public Task<bool> Done { get; set; } = Task.FromResult(false);

        public IReadOnlyList<RectD> Places
        {
            get
            {
                lock (_places)
                {
                    return [.. _places, .. Other?.Places ?? []];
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
    }
}
