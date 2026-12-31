using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Sarv.Windows.Seeing;

/// <summary>Finds buttons, menus and the like by name, only in the window that the shape is on.</summary>
public sealed class ElementFinder(IWindowTracker windows) : IElementFinder
{
    private static readonly TimeSpan Longest = TimeSpan.FromMilliseconds(150);

    private readonly Automation _automation = new();

    public Task<RectD?> FindAsync(string name, RectD near, CancellationToken ct)
    {
        var word = NameMatch.WordToLookFor(name);
        return word.Length == 0
            ? Task.FromResult<RectD?>(null)
            : _automation.AskAsync(automation => Find(automation, name, word, near), null, Longest, ct);
    }

    private RectD? Find(IUIAutomation2 automation, string name, string word, RectD near)
    {
        if (windows.WindowAt(new(near.X + (near.Width / 2), near.Y + (near.Height / 2))) is not { } id || windows.Where(id) is not { } window)
        {
            return null;
        }

        // One question to the other program: whatever has the word in its name and is in sight, with name and place.
        var named = automation.CreatePropertyConditionEx(UIA_PROPERTY_ID.UIA_NamePropertyId, word,
            PropertyConditionFlags.PropertyConditionFlags_IgnoreCase | PropertyConditionFlags.PropertyConditionFlags_MatchSubstring);
        var inSight = automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_IsOffscreenPropertyId, false);
        var wanted = automation.CreateCacheRequest();
        wanted.AddProperty(UIA_PROPERTY_ID.UIA_NamePropertyId);
        wanted.AddProperty(UIA_PROPERTY_ID.UIA_BoundingRectanglePropertyId);
        var found = automation.ElementFromHandle((HWND)(nint)id)
            .FindAllBuildCache(TreeScope.TreeScope_Descendants, automation.CreateAndCondition(named, inSight), wanted);
        if (found is null)
        {
            return null;
        }

        var things = Enumerable.Range(0, found.Length).Select(i => found.GetElement(i))
            .Select(e => (e.CachedName.ToString(), Automation.ToRect(e.CachedBoundingRectangle))).ToList();
        return NameMatch.Best(name, near, window.Bounds, things) is { } best ? things[best].Item2 : null;
    }
}
