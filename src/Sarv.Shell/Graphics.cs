using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media;
using Sarv.Shell.Logic;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Sarv.Shell;

internal static class Graphics
{
    private static string? _before;
    private static bool _isChanged;

    /// <summary>
    /// Runs before anything else in the program, because the driver reads this when WinUI loads it. The driver itself
    /// has put its own choice there by then.
    /// </summary>
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255", Justification = "WinUI writes the program's Main itself.")]
    internal static void ChooseTheScreensCard()
    {
        if (GraphicsChoice.AsksForTheScreensCard(ScreenCards()))
        {
            (_before, _isChanged) = (Environment.GetEnvironmentVariable(GraphicsChoice.Variable), true);
            Environment.SetEnvironmentVariable(GraphicsChoice.Variable, GraphicsChoice.Integrated);
        }
    }

    /// <summary>
    /// Call once WinUI has drawn its first frames, and before the speech model is loaded: on the card of the screen that
    /// takes 25 times as long.
    /// </summary>
    private static void LetTheDriverChooseAgain()
    {
        if (_isChanged)
        {
            _isChanged = false;
            Environment.SetEnvironmentVariable(GraphicsChoice.Variable, _before);
        }
    }

    /// <summary>The same as soon as WinUI has drawn enough to have made its choice.</summary>
    /// <param name="then">What had to wait for it.</param>
    internal static void LetTheDriverChooseAgainOnceDrawn(Action? then = null)
    {
        var frames = 0;
        CompositionTarget.Rendering += OnFrame;
        void OnFrame(object? sender, object e)
        {
            if (++frames == 5)
            {
                CompositionTarget.Rendering -= OnFrame;
                LetTheDriverChooseAgain();
                then?.Invoke();
            }
        }
    }

    private static List<string> ScreenCards()
    {
        var cards = new List<string>();
        var card = new DISPLAY_DEVICEW { cb = (uint)Marshal.SizeOf<DISPLAY_DEVICEW>() };
        for (uint i = 0; PInvoke.EnumDisplayDevices(null, i, ref card, 0); i++)
        {
            if (card.StateFlags.HasFlag(DISPLAY_DEVICE_STATE_FLAGS.DISPLAY_DEVICE_ATTACHED_TO_DESKTOP))
            {
                cards.Add(card.DeviceID.ToString());
            }
        }

        return cards;
    }
}
