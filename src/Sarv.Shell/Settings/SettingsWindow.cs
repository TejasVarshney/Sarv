using Sarv.Core.Settings;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Settings;

/// <summary>In the order of the slate.</summary>
public enum SettingsPage
{
    Ai,
    Learning,
    Voice,
    Shortcut,
    Look,
    Privacy,
}

/// <summary>The settings. Every change counts at once.</summary>
internal sealed class SettingsWindow
{
    private readonly ISettingsStore _store;

    public SettingsWindow(SettingsLogic settings, Parts parts)
    {
        _store = parts.Settings;
        Pages = new(settings, parts);
        Window = new(Texts.Get(Text.Settings),
        [
            Page(Text.PageAi, () => Pages.Ai(withBoard: true)), Page(Text.PageLearning, Pages.Learning), Page(Text.PageVoice, Pages.Voice),
            Page(Text.PageShortcut, Pages.Shortcut), Page(Text.PageLook, Pages.Look), Page(Text.PagePrivacy, () => Pages.Privacy(() => Window!.Everything)),
        ], settings.Settings.PenColour, canChoose: true);
        Pages.Tell = Window.Tell;
        Window.Left += Pages.Leave;
        _store.Changed += OnChanged;
        Window.Closed += (_, _) => _store.Changed -= OnChanged;
    }

    public SlateWindow Window { get; }

    public Pages Pages { get; }

    public void Show(SettingsPage page) => Window.Show((int)page);

    private static SlatePage Page(Text name, Func<IEnumerable<Microsoft.UI.Xaml.UIElement>> make) => new(Texts.Get(name), Texts.Get(name), make);

    private void OnChanged(SarvSettings now) => Window.DispatcherQueue.Queue(() => Window.PenColour = now.PenColour);
}
