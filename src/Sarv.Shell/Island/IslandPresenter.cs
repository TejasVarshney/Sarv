using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Input;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Shell.Logic;
using Windows.UI.ViewManagement;

namespace Sarv.Shell.Island;

/// <param name="Do">What the student asked for that is not about the teacher or the drawings: saving, settings, help.</param>
internal sealed record IslandParts(Teacher Teacher, IDrawingStage Stage, ISettingsStore Settings, IDesktop Desktop, Action<IslandAction> Do);

/// <summary>Joins the island's window with the teacher and the drawings. Belongs to the app's own thread.</summary>
internal sealed class IslandPresenter : IDisposable
{
    /// <summary>How often it looks whether the pointer is on another monitor, or an app fills the screen.</summary>
    private static readonly TimeSpan LookAround = TimeSpan.FromMilliseconds(500);

    private readonly IslandWindow _window;
    private readonly IslandParts _parts;
    private readonly IslandControl _control;
    private readonly LevelMeter _meter = new();
    private readonly UISettings _windows = new();
    private readonly DispatcherQueueTimer _timer;
    private IslandFace? _face;
    private bool _isFullScreen;

    public IslandPresenter(IslandWindow window, IslandParts parts, TimeProvider time)
    {
        (_window, _parts) = (window, parts);
        _control = new(time, OnThread);
        _control.Changed += Refresh;
        _control.KeyboardWanted += () =>
        {
            _window.TakeKeyboard();
            _face?.UpdateLayout();
            _face?.TextBox.Focus(FocusState.Programmatic);
        };
        _control.KeyboardDone += _window.GiveKeyboardBack;
        _control.ProblemOver += parts.Teacher.Stop;

        parts.Teacher.Changed += OnTeacher;
        parts.Teacher.Level += _meter.Hear;
        parts.Teacher.TextBoxWanted += OnTextBoxWanted;
        parts.Stage.Changed += OnStage;
        parts.Settings.Changed += OnSettings;

        window.PointerCame += _control.PointerCame;
        window.PointerWent += _control.PointerWent;
        window.Clicked += _control.Click;
        window.KeyboardLost += _control.KeyboardLost;
        window.EscapePressed += OnEscape;
        window.DisplayChanged += () => MoveTo(_parts.Desktop.Monitors().FirstOrDefault(m => m.DeviceName == _window.Monitor.DeviceName));

        _timer = window.DispatcherQueue.CreateTimer();
        _timer.Interval = LookAround;
        _timer.Tick += (_, _) => Safely.Do(OnLookAround);
        _timer.Start();
        OnLookAround();
        Refresh();
        window.Appear();
    }

    public IslandWindow Window => _window;

    public IslandView? View => _face?.View;

    /// <summary>For the icon and for a second copy of the app: the student wants the island now.</summary>
    public void Open() => _control.OfferTextBox();

    /// <summary>What a screen reader calls the thing that has the keyboard.</summary>
    public string Focused() => FocusManager.GetFocusedElement(_window.Content.XamlRoot) is UIElement at
        ? FrameworkElementAutomationPeer.CreatePeerForElement(at)?.GetName() ?? at.GetType().Name
        : "";

    /// <summary>As after a click on the pill.</summary>
    public void Click() => _control.Click();

    public void Dispose()
    {
        _timer.Stop();
        _parts.Teacher.Changed -= OnTeacher;
        _parts.Teacher.Level -= _meter.Hear;
        _parts.Teacher.TextBoxWanted -= OnTextBoxWanted;
        _parts.Stage.Changed -= OnStage;
        _parts.Settings.Changed -= OnSettings;
        _window.Close();
    }

    private void OnThread(Action action) => _window.DispatcherQueue.Queue(action);

    private void OnTeacher(TeacherView view) => OnThread(Refresh);

    private void OnStage() => OnThread(Refresh);

    private void OnSettings(SarvSettings settings) => OnThread(() =>
    {
        // The pen may have another colour.
        _face = null;
        Refresh();
    });

    private void OnTextBoxWanted() => OnThread(_control.OfferTextBox);

    private void OnEscape()
    {
        _control.Close();
        if (_parts.Teacher.View.State == TeacherState.Problem)
        {
            _parts.Teacher.Stop();
        }
    }

    private void OnLookAround()
    {
        var state = _parts.Teacher.View.State;
        if (state is TeacherState.Idle && !_control.IsOpen)
        {
            MoveTo(_parts.Desktop.MonitorAtPointer());
        }

        var isFullScreen = _parts.Desktop.FrontWindow() is { } front && FullScreen.Is(front.Bounds, front.HasTitle, _window.Monitor.Bounds);
        if (isFullScreen != _isFullScreen)
        {
            _isFullScreen = isFullScreen;
            Refresh();
        }
    }

    private void MoveTo(MonitorInfo? monitor)
    {
        if (monitor is null || monitor == _window.Monitor)
        {
            return;
        }

        _window.MoveTo(monitor);
        _face = null;
        Refresh();
    }

    private void Refresh()
    {
        var teacher = _parts.Teacher.View;
        var settings = _parts.Settings.Current;
        IslandView View() => IslandLogic.Show(teacher, _parts.Stage.HasDrawings, _parts.Stage.Hidden, _control.IsOpen, _isFullScreen, settings);

        // This may close the island, and then comes back here before it returns.
        _control.Follow(teacher, View());
        var view = View();
        if (view == _face?.View)
        {
            return;
        }

        var isMoving = _windows.AnimationsEnabled;
        if (_face?.CanBecome(view) == true)
        {
            _face.Become(view);
            _window.ChangeTo(_face.Pill, atOnce: !isMoving);
            return;
        }

        var face = new IslandFace(view, new(Colours.Parse(settings.PenColour), _meter, _window.Widest, isMoving));
        face.Pressed += OnPressed;
        face.Asked += _parts.Teacher.Ask;
        face.Resized += () => _window.ChangeTo(face.Pill, atOnce: !isMoving);
        _face = face;
        _window.Show(face, () => Fitted(face), isMoving);
        if (view.Announcement is { } said)
        {
            FrameworkElementAutomationPeer.CreatePeerForElement(face).RaiseNotificationEvent(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, said, "Sarv");
        }
    }

    private static Pill Fitted(IslandFace face)
    {
        face.Fit();
        return face.Pill;
    }

    private void OnPressed(IslandAction action)
    {
        switch (action)
        {
            case IslandAction.Clear:
                _parts.Teacher.Clear();
                break;
            case IslandAction.Undo:
                _parts.Teacher.Undo();
                break;
            case IslandAction.Hide:
            case IslandAction.Show:
                _parts.Stage.Hidden = action == IslandAction.Hide;
                break;
            case IslandAction.Stop:
            case IslandAction.Dismiss:
                _parts.Teacher.Stop();
                break;
            case IslandAction.Retry:
                _parts.Teacher.Retry();
                break;
            case IslandAction.Continue:
                _parts.Teacher.Continue();
                break;
            default:
                _control.Close();
                _parts.Do(action);
                break;
        }
    }
}
