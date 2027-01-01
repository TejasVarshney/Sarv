using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Sarv.Proof.Boards;

/// <summary>
/// Reads one of our own windows, and presses what is in it, as a screen reader does: through UI Automation. The mouse, the
/// keyboard and the window in front stay as they are.
/// </summary>
internal sealed class Reader(nint window)
{
    private readonly IUIAutomation2 _windows = (IUIAutomation2)new CUIAutomation8();

    /// <summary>What all things with this beginning of a name are called, in their order.</summary>
    public IReadOnlyList<string> Names(string beginning = "") => [.. All().Select(e => e.Name).Where(n => n.StartsWith(beginning, StringComparison.Ordinal) && n.Length > 0)];

    /// <returns>False when nothing of this name can be pressed.</returns>
    public bool Press(string beginning)
    {
        foreach (var (element, name) in All())
        {
            if (!name.StartsWith(beginning, StringComparison.Ordinal))
            {
                continue;
            }

            if (element.GetCurrentPattern(UIA_PATTERN_ID.UIA_InvokePatternId) is IUIAutomationInvokePattern button)
            {
                button.Invoke();
                return true;
            }

            // One that stays pressed.
            if (element.GetCurrentPattern(UIA_PATTERN_ID.UIA_TogglePatternId) is IUIAutomationTogglePattern toggle)
            {
                toggle.Toggle();
                return true;
            }
        }

        return false;
    }

    /// <summary>Puts a text into a text box, in place of what stands there.</summary>
    /// <returns>False when nothing of this name takes a text.</returns>
    public unsafe bool Write(string beginning, string text)
    {
        foreach (var (element, name) in All())
        {
            if (name.StartsWith(beginning, StringComparison.Ordinal)
                && element.GetCurrentPattern(UIA_PATTERN_ID.UIA_ValuePatternId) is IUIAutomationValuePattern box)
            {
                var value = (BSTR)Marshal.StringToBSTR(text);
                try
                {
                    box.SetValue(value);
                }
                finally
                {
                    Marshal.FreeBSTR((nint)value.Value);
                }

                return true;
            }
        }

        return false;
    }

    /// <summary>Puts the cursor of a text box behind its last letter, or before its first.</summary>
    /// <returns>False when nothing of this name has a text.</returns>
    public bool PutCursor(string beginning, bool atEnd)
    {
        foreach (var (element, name) in All())
        {
            if (name.StartsWith(beginning, StringComparison.Ordinal)
                && element.GetCurrentPattern(UIA_PATTERN_ID.UIA_TextPatternId) is IUIAutomationTextPattern text)
            {
                var (from, to) = (TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start, TextPatternRangeEndpoint.TextPatternRangeEndpoint_End);
                var place = text.DocumentRange;
                if (atEnd)
                {
                    (from, to) = (to, from);
                }

                place.MoveEndpointByRange(to, place, from);
                place.Select();
                return true;
            }
        }

        return false;
    }

    private IEnumerable<(IUIAutomationElement Element, string Name)> All()
    {
        var found = _windows.ElementFromHandle((HWND)window).FindAll(TreeScope.TreeScope_Descendants, _windows.CreateTrueCondition());
        for (var i = 0; i < found.Length; i++)
        {
            var element = found.GetElement(i);
            yield return (element, element.CurrentName.ToString());
        }
    }
}
