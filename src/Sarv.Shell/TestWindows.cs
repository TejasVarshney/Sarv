using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Sarv.Core.Listening;
using Sarv.Core.Settings;
using Sarv.Fakes;
using Sarv.Shell.FirstStart;
using Sarv.Shell.Logic;
using Sarv.Shell.Settings;

namespace Sarv.Shell;

/// <summary>Shows the windows with stand-ins, page by page, for the pictures the proof program takes. Saves nothing.</summary>
internal sealed class TestWindows
{
    private readonly SarvFolders _folders = new(Path.Combine(AppContext.BaseDirectory, "test-windows"), @"C:\Users\Student\Documents\Sarv");
    private readonly FakeSettings _store = new(new() { Age = AgeBand.Adult });
    private readonly Parts _parts;
    private readonly SettingsLogic _settings;
    private ElementTheme _theme = ElementTheme.Light;
    private BoardWindow? _window;
    private SettingsWindow? _settingsWindow;

    public TestWindows()
    {
        _parts = Parts.StandIns(_store);
        _settings = new(_store, _parts.Secrets, _parts.Checks, _folders);
        ((FakeAiChecks)_parts.Checks).Statuses[ConnectionIds.Codex] = new(false, Core.Ai.AiFailure.SignedOut, "");
        ((FakeAiChecks)_parts.Checks).Statuses[ConnectionIds.AnthropicApi] = new(false, Core.Ai.AiFailure.SignedOut, "");

        // Keeps the program alive while one window gives way to the next.
        _keep = new() { Title = "Sarv test" };
        Orders.Obey(_keep.DispatcherQueue, Obey);
        Console.WriteLine("ready");
    }

    private readonly Window _keep;

    private string Obey(string order)
    {
        switch (order.Split(' '))
        {
            case ["theme", var theme]:
                _theme = theme == "dark" ? ElementTheme.Dark : ElementTheme.Light;
                break;
            case ["age", var age]:
                _store.Save(_store.Current with { Age = Enum.Parse<AgeBand>(age), Quick = new(age == "Adult" ? "claude-code" : "anthropic-api", "claude-sonnet-5-6") });
                break;
            case ["pen", var colour]:
                _store.Save(_store.Current with { PenColour = colour });
                break;
            case ["no-hindi"]:
                ((FakeSpeaker)_parts.Speaker).HasHindiVoice = false;
                break;
            case ["key"]:
                _settings.SaveKey("sk-ant-test");
                break;
            case ["page", var page]:
                _settingsWindow = new(_settings, _parts);
                _settingsWindow.Show(Enum.Parse<SettingsPage>(page));
                return Show(_settingsWindow.Window);
            case ["end"]:
                _window!.ScrollToEnd();
                break;
            case ["ask-to-delete"]:
                _ = _settingsWindow!.Pages.AskToDeleteAsync(_settingsWindow.Window.Everything);
                break;
            case ["card", var card]:
                Directory.CreateDirectory(_folders.Private);
                File.WriteAllText(_folders.FirstStart, card);
                var gate = new TutorGate(_parts.Tutor, _store);
                var first = Show(new FirstStartWindow(new(_settings), _settings, _parts, _parts.MakeTeacher(gate), gate).Window);
                Directory.Delete(_folders.Private, recursive: true);
                return first;
            case ["hold"]:
                ((FakeTalkKey)_parts.Key).Raise(TalkKeyEvent.Started);
                break;
            default:
                return $"unknown: {order}";
        }

        return "done";
    }

    private string Show(BoardWindow window)
    {
        window.Everything.RequestedTheme = _theme;
        window.AppWindow.Show(activateWindow: false);

        // Above the window behind it without taking the keyboard, but not above everything for good: these are ordinary
        // windows, and one that was left open would lie over the checks of others.
        var presenter = (OverlappedPresenter)window.AppWindow.Presenter;
        presenter.IsAlwaysOnTop = true;
        presenter.IsAlwaysOnTop = false;
        _window?.Close();
        _window = window;
        return $"{WinRT.Interop.WindowNative.GetWindowHandle(window)}";
    }
}
