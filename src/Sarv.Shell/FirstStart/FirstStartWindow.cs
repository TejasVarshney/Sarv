using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Sarv.Core.Listening;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Shell.Logic;
using Sarv.Shell.Settings;

namespace Sarv.Shell.FirstStart;

/// <summary>What Sarv has to know before the first question, one card at a time. It can be closed and goes on there later.</summary>
internal sealed class FirstStartWindow
{
    private readonly FirstStartLogic _logic;
    private readonly SettingsLogic _settings;
    private readonly Parts _parts;
    private readonly Pages _pages;
    private readonly Teacher _teacher;
    private readonly TutorGate _gate;
    private readonly Button _next;
    private readonly Button _back;
    private TextBlock? _tried;

    public FirstStartWindow(FirstStartLogic logic, SettingsLogic settings, Parts parts, Teacher teacher, TutorGate gate)
    {
        (_logic, _settings, _parts, _teacher, _gate) = (logic, settings, parts, teacher, gate);
        _pages = new(settings, parts);
        SlatePage[] cards =
        [
            Card(Text.StepWho, Text.CardWho, () => [_pages.Who(isTitled: true)]),
            Card(Text.StepLevel, Text.CardLevel, () => [_pages.Level(), _pages.Language()]),
            Card(Text.StepAi, Text.CardAi, () => _pages.Ai(withBoard: false)),
            Card(Text.StepMicrophone, Text.CardMicrophone, () => [_pages.Microphone(), _pages.Hearing()]),
            Card(Text.StepShortcut, Text.CardShortcut, TryTheKeys),
            Card(Text.StepReady, Text.CardReady, Ready),
        ];
        Window = new(Texts.Get(Text.TrayName), cards[(int)logic.First..], settings.Settings.PenColour, canChoose: false);
        _back = Build.Press(Texts.Get(Text.Back), () =>
        {
            _logic.Back();
            Show();
        });
        _next = Build.Press("", () =>
        {
            _logic.Next();
            Show();
        });
        _next.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        Window.Footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { _back, _next } };
        _pages.Tell = message =>
        {
            Window.Tell(message);
            Follow();
        };
        Window.Left += _pages.Leave;
        parts.Key.Happened += OnKey;
        Window.Closed += (_, _) =>
        {
            parts.Key.Happened -= OnKey;
            _gate.IsTryingOut = false;
        };
        Show();
    }

    public SlateWindow Window { get; }

    private static SlatePage Card(Text name, Text title, Func<IEnumerable<UIElement>> make) => new(Texts.Get(name), Texts.Get(title), make);

    private void Show()
    {
        if (_logic.Step is not { } step)
        {
            Window.Close();
            return;
        }

        _tried = null;

        // Before the keys can be used at all, and only while they are being tried.
        _gate.IsTryingOut = step == FirstStep.Shortcut;
        Window.Show(step - _logic.First);
        Follow();
    }

    private void Follow()
    {
        _next.Content = Texts.Get(_logic.Step == FirstStep.Ready ? Text.Finish : Text.Next);
        _next.IsEnabled = _logic.CanGoOn;
        _back.Visibility = _logic.CanGoBack ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement[] TryTheKeys()
    {
        string Ask() => Texts.Get(Text.TryTheKeys, Pages.NameOf(_settings.Settings.Shortcut));
        var tried = Build.Plain(Ask());
        AutomationProperties.SetLiveSetting(tried, AutomationLiveSetting.Polite);
        _tried = tried;
        return [_pages.HoldToTalk(() => tried.Text = Ask()), tried];
    }

    private UIElement[] Ready() =>
    [
        Build.Plain(Texts.Get(Text.ReadyHelp, Pages.NameOf(_settings.Settings.Shortcut))),
        Build.Plain(Texts.Get(Text.ReadyWhere)),
        _pages.StartWithWindows(),
    ];

    /// <summary>Comes from the thread of the keyboard, which must go on whatever happens here.</summary>
    private void OnKey(TalkKeyEvent e) => Safely.Do(() => Try(e));

    private void Try(TalkKeyEvent e)
    {
        if (!_gate.IsTryingOut)
        {
            return;
        }

        // What went wrong with the microphone stays on the island.
        var state = _teacher.View.State;
        if (e == TalkKeyEvent.Released && state != TeacherState.Problem)
        {
            // Trying is not asking. The gate would stop it too, but then with a message about the AI.
            _teacher.Stop();
        }

        if (e is TalkKeyEvent.Started or TalkKeyEvent.Released)
        {
            Window.DispatcherQueue.Queue(() =>
            {
                if (_tried is { } tried)
                {
                    tried.Text = Texts.Get(FirstStartLogic.AfterTrying(e, state), Pages.NameOf(_settings.Settings.Shortcut));
                }
            });
        }
    }
}
