using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Sarv.Core.Listening;
using Sarv.Core.Settings;
using Sarv.Fakes;
using Sarv.Shell.FirstStart;
using Sarv.Shell.Logic;
using Sarv.Shell.Settings;

namespace Sarv.Shell.Testing;

/// <summary>Shows the windows with stand-ins, page by page, for the pictures the proof program takes. Saves nothing.</summary>
internal sealed class TestWindows
{
    private readonly SarvFolders _folders = new(Path.Combine(AppContext.BaseDirectory, "test-windows"), @"C:\Users\Student\Documents\Sarv");
    private readonly FakeSettings _store = new(new() { Age = AgeBand.Adult });
    private readonly Parts _parts;
    private readonly SettingsLogic _settings;
    private ElementTheme _theme = ElementTheme.Light;
    private SlateWindow? _window;
    private SettingsWindow? _settingsWindow;

    public TestWindows()
    {
        _parts = StandIns.Make(_store, Path.Combine(_folders.Private, "models"));
        _settings = new(_store, _parts.Secrets, _parts.Checks, _folders);
        ((FakeAiChecks)_parts.Checks).Statuses[ConnectionIds.Codex] = new(false, Core.Ai.AiFailure.SignedOut, "");
        ((FakeAiChecks)_parts.Checks).Statuses[ConnectionIds.Api] = new(false, Core.Ai.AiFailure.SignedOut, "");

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
                _store.Save(_store.Current with { Age = Enum.Parse<AgeBand>(age), Quick = new(age == "Adult" ? "claude-code" : "api", "claude-sonnet-5-6") });
                break;
            case ["deep", var deep]:
                _settings.ChooseDeep(deep);
                break;
            case ["prefer", ..]:
                _store.Save(_store.Current with { Preferences = [.. _store.Current.Preferences, order["prefer ".Length..]] });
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
            case ["type-key", var typed]:
                Find<PasswordBox>(_window!.Everything)!.Password = typed;
                break;
            case ["typed-key"]:
                return $"{Find<PasswordBox>(_window!.Everything)?.Password}";
            case ["choose", ..]:
                Find<RadioButton>(_window!.Everything, b => AutomationProperties.GetName(b) == order["choose ".Length..])!.IsChecked = true;
                break;
            case ["page", var page]:
                _settingsWindow = new(_settings, _parts);
                _settingsWindow.Show(Enum.Parse<SettingsPage>(page));
                return Show(_settingsWindow.Window);
            case ["download"]:
                _ = _parts.Speech.GetAsync(_store.Current.SpeechModel);
                break;
            case ["stop-download"]:
                _ = _parts.Speech.StopAsync();
                break;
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
                var first = Show(new FirstStartWindow(new(_settings, asksForAge: true), _settings, _parts, _parts.MakeTeacher(gate), gate).Window);
                Directory.Delete(_folders.Private, recursive: true);
                return first;
            case ["open-list"]:
                // Lists and hints are windows of their own.
                var list = Find<ComboBox>(_window!.Everything)!;
                var hint = new ToolTip { Content = "Hint" };
                ToolTipService.SetToolTip(list, hint);
                hint.IsOpen = true;
                list.IsDropDownOpen = true;
                break;
            case ["hold"]:
                ((FakeTalkKey)_parts.Key).Raise(TalkKeyEvent.Started);
                break;
            default:
                return $"unknown: {order}";
        }

        return "done";
    }

    private static T? Find<T>(DependencyObject from, Func<T, bool>? isMeant = null)
        where T : DependencyObject =>
        from is T found && isMeant?.Invoke(found) != false ? found : Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(from))
            .Select(i => Find(VisualTreeHelper.GetChild(from, i), isMeant)).FirstOrDefault(f => f is not null);

    private string Show(SlateWindow window)
    {
        window.Everything.RequestedTheme = _theme;

        // First, because when the window in front closes, Windows brings the one behind to the front, over the new one.
        _window?.Close();
        window.AppWindow.Show(activateWindow: false);
        window.PutAbove();
        _window = window;
        return $"{WinRT.Interop.WindowNative.GetWindowHandle(window)}";
    }
}
