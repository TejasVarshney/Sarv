using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Input;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Shell.Logic;
using Windows.UI.ViewManagement;

namespace Sarv.Shell.Island;

/// <param name="Do">What the student asked for that is not about the teacher or the drawings: saving, settings, help.</param>
internal sealed record IslandParts(
    Teacher Teacher, IDrawingStage Stage, IBoardStage Board, ISettingsStore Settings, IDesktop Desktop, Action<IslandAction> Do);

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

    /// <summary>The face has the wrong size or colour now, whatever it shows.</summary>
    private bool _isStale;
    private string _penColour = "";

    /// <summary>What the student typed and has not asked yet. They may look something up in another window meanwhile.</summary>
    private string _draft = "";

    /// <summary>Said once, and only while nothing else goes on.</summary>
    private IslandNotice? _notice;

    public IslandPresenter(IslandWindow window, IslandParts parts, TimeProvider time)
    {
        (_window, _parts) = (window, parts);
        _control = new(time, OnThread);
        _control.Changed += Refresh;
        _control.KeyboardWanted += () =>
        {
            if (!_window.TakeKeyboard())
            {
                _control.KeyboardRefused();
                return;
            }

            _face?.UpdateLayout();
            _face?.TextBox.Focus(FocusState.Programmatic);
            TypingBegan?.Invoke();
        };
        _control.KeyboardDone += _window.GiveKeyboardBack;
        _control.MessageOver += () =>
        {
            Say(null);

            // The student may have begun to speak in this very moment.
            if (parts.Teacher.View.State == TeacherState.Problem)
            {
                parts.Teacher.Stop();
            }
        };

        parts.Teacher.Changed += OnTeacher;
        parts.Teacher.Level += _meter.Hear;
        parts.Teacher.TextBoxWanted += OnTextBoxWanted;
        parts.Stage.Changed += OnStage;
        parts.Board.Changed += OnBoard;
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

    /// <summary>The student clicked to type a question.</summary>
    public event Action? TypingBegan;

    public IslandWindow Window => _window;

    public IslandView? View => _face?.View;

    /// <summary>The student is at it, so a message would not be seen.</summary>
    public bool IsTyping => _control.IsTyping;

    /// <summary>Shows a message for a few seconds. Null takes it away.</summary>
    public void Say(IslandNotice? notice)
    {
        if (_notice is not null)
        {
            // The same words again get their full time again.
            _notice = null;
            Refresh();
        }

        if (notice is not null)
        {
            _notice = notice;
            Refresh();
        }
    }

    /// <summary>
    /// For the icon and for a second copy of the app: the student wants the island now. That is as good as a click on it,
    /// and the only way there without a mouse.
    /// </summary>
    public void Open() => _control.Click();

    /// <summary>What a screen reader calls the thing that has the keyboard.</summary>
    public string Focused() => FocusManager.GetFocusedElement(_window.Content.XamlRoot) is UIElement at
        ? FrameworkElementAutomationPeer.CreatePeerForElement(at)?.GetName() ?? at.GetType().Name
        : "";

    /// <summary>As when the pointer rests on it: open, but the keyboard stays where it is.</summary>
    public void OpenOnly() => _control.OfferTextBox();

    /// <summary>For checks: what the student typed so far.</summary>
    public string Typed
    {
        get => _face?.TextBox.Text ?? "";
        set => _face!.TextBox.Text = value;
    }

    /// <summary>For checks: the left and top edge of one of its buttons, in screen pixels.</summary>
    public (double X, double Y)? WhereIs(IslandAction action)
    {
        if (_face?.ButtonFor(action) is not { } button)
        {
            return null;
        }

        var at = button.TransformToVisual(_face).TransformPoint(default);
        var pill = _window.PillOnScreen;
        return (pill.X + (at.X * _window.Scale), pill.Y + (at.Y * _window.Scale));
    }

    /// <summary>For checks: as after a click on More.</summary>
    public void ShowMore() => _face!.ShowMore();

    public bool ShowsMore => _face?.IsMoreOpen == true;

    /// <summary>As after a click on the pill.</summary>
    public void Click() => _control.Click();

    public void Dispose()
    {
        _timer.Stop();
        _parts.Teacher.Changed -= OnTeacher;
        _parts.Teacher.Level -= _meter.Hear;
        _parts.Teacher.TextBoxWanted -= OnTextBoxWanted;
        _parts.Stage.Changed -= OnStage;
        _parts.Board.Changed -= OnBoard;
        _parts.Settings.Changed -= OnSettings;
        _window.Close();
    }

    private void OnThread(Action action) => _window.DispatcherQueue.Queue(action);

    private void OnTeacher(TeacherView view) => OnThread(Refresh);

    private void OnStage() => OnThread(Refresh);

    private void OnBoard() => OnThread(() =>
    {
        LookForFullScreen();
        Refresh();
    });

    private void OnSettings(SarvSettings settings) => OnThread(() =>
    {
        _isStale |= settings.PenColour != _penColour;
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
        _window.RememberFront();
        var state = _parts.Teacher.View.State;
        if (state is TeacherState.Idle && !_control.IsOpen)
        {
            MoveTo(_parts.Desktop.MonitorAtPointer());
        }

        var before = _isFullScreen;
        LookForFullScreen();
        if (_isFullScreen != before)
        {
            Refresh();
        }
    }

    private void LookForFullScreen() => _isFullScreen = _parts.Desktop.FrontWindow() is { } front
        && FullScreen.Is(front.Bounds, front.HasTitle, _window.Monitor.Bounds, _parts.Board.Monitor?.Bounds);

    private void MoveTo(MonitorInfo? monitor)
    {
        if (monitor is null || monitor == _window.Monitor)
        {
            return;
        }

        _window.MoveTo(monitor);
        _isStale = true;
        Refresh();
    }

    private void Refresh()
    {
        var teacher = _parts.Teacher.View;
        var settings = _parts.Settings.Current;
        if (teacher.State != TeacherState.Idle || _control.IsTyping)
        {
            _notice = null;
        }

        var onBoard = _parts.Board.IsOpen;
        var hasDrawings = onBoard ? _parts.Board.Sight.Blocks.Count > 0 : _parts.Stage.HasDrawings;
        IslandView View() => IslandLogic.Show(
            teacher, hasDrawings, _parts.Stage.Hidden, _control.IsOpen, _isFullScreen, settings, _control.IsTyping, _notice, onBoard);

        // This may close the island, and then comes back here before it returns.
        _control.Follow(teacher, View());
        var view = View();
        if (!_isStale && view == _face?.View)
        {
            return;
        }

        var isMoving = _windows.AnimationsEnabled;
        if (!_isStale && _face?.CanBecome(view) == true)
        {
            _face.Become(view);
            _window.ChangeTo(_face.Pill, atOnce: !isMoving);
            return;
        }

        if (_face is { View.HasTextBox: true })
        {
            _draft = _face.TextBox.Text;
        }

        (_isStale, _penColour) = (false, settings.PenColour);
        var face = new IslandFace(view, new(Colours.Parse(settings.PenColour), _meter, _window.Widest, isMoving))
        {
            // Whoever clicks on the details wants to copy them, and gets the keyboard and a text box for that.
            IsMoreOpen = _face is { IsMoreOpen: true } && view.Detail is not null && view.Detail == _face.View.Detail,
        };
        face.Pressed += OnPressed;
        face.TextBox.Text = _draft;
        face.TextBox.SelectionStart = _draft.Length;
        face.Asked += OnAsked;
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

    private void OnAsked(string question)
    {
        // Not only when the teacher begins: "clear that" is done before the island hears that it began.
        _draft = "";
        _control.Close();
        _parts.Teacher.Ask(question);
    }

    /// <summary>What a button of the island does. Checks call it in place of a click.</summary>
    internal void OnPressed(IslandAction action)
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
                _parts.Teacher.Stop();
                break;
            case IslandAction.Dismiss:
                _control.Close();
                _parts.Teacher.Stop();
                break;
            case IslandAction.Retry:
                _parts.Teacher.Retry();
                break;
            case IslandAction.Continue:
                _parts.Teacher.Continue();
                break;
            case IslandAction.Board:
                _control.Close();
                _parts.Teacher.OpenBoard();
                break;
            case IslandAction.GoDeeper:
                _parts.Teacher.GoDeeper();
                break;
            default:
                Say(null);
                _control.Close();
                _parts.Do(action);
                break;
        }
    }
}
