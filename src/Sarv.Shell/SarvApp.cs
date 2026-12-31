using Microsoft.UI.Xaml;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Shell.FirstStart;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Sarv.Shell.Settings;
using Sarv.Windows;

namespace Sarv.Shell;

/// <summary>The running app: the island, the icon, the windows, and the teacher behind them. Belongs to the app's own thread.</summary>
internal sealed class SarvApp
{
    private readonly Parts _parts;
    private readonly SettingsLogic _settings;
    private readonly AppLog _log;
    private readonly TutorGate _gate;
    private readonly Teacher _teacher;
    private readonly TrayIcon _icon;
    private SettingsWindow? _settingsWindow;
    private FirstStartWindow? _firstStart;
    private bool _isQuitting;

    public SarvApp(Parts parts, SarvFolders folders, AppLog log, IDesktop desktop)
    {
        (_parts, _log) = (parts, log);
        _settings = new(parts.Settings, parts.Secrets, parts.Checks, folders);
        _gate = new(parts.Tutor, parts.Settings);
        _teacher = parts.MakeTeacher(_gate);
        _teacher.Changed += log.Follow;
        parts.Key.Shortcut = parts.Settings.Current.Shortcut;

        var monitor = desktop.MonitorAtPointer() ?? Monitors.All().First(m => m.IsPrimary);
        Island = new(new(monitor, isCaptured: false), new(_teacher, parts.Stage, parts.Settings, desktop, Do), TimeProvider.System);

        _icon = new(PenColours.Read(parts.Settings.Current.PenColour));
        _icon.OpenWanted += Open;
        _icon.QuitWanted += Quit;
        _icon.PauseChanged += () =>
        {
            _parts.Key.Paused = _icon.IsPaused;
            if (_icon.IsPaused)
            {
                _teacher.Stop();
            }

            _log.Note(_icon.IsPaused ? LogNote.Paused : LogNote.GoesOn);
        };
        parts.Settings.Changed += OnSettings;

        // From here on the speech model may be loaded; before, it would end up on the slow graphics card.
        Graphics.LetTheDriverChooseAgainOnceDrawn();
    }

    /// <summary>From here on a new copy may start.</summary>
    public event Action? IsQuitting;

    public IslandPresenter Island { get; }

    public Teacher Teacher => _teacher;

    public TrayIcon Icon => _icon;

    public BoardWindow? OpenWindow => _firstStart?.Window ?? _settingsWindow?.Window;

    /// <summary>Goes on with the first start if it is not over yet.</summary>
    /// <returns>Whether there was something left of it.</returns>
    public bool GoOnWithFirstStart()
    {
        if (_firstStart is { } open)
        {
            open.Window.Activate();
            return true;
        }

        var logic = new FirstStartLogic(_settings);
        if (logic.Step is null)
        {
            return false;
        }

        _firstStart = new(logic, _settings, _parts, _teacher, _gate);
        _firstStart.Window.Closed += (_, _) => _firstStart = null;
        _firstStart.Window.Activate();
        return true;
    }

    /// <summary>The student wants Sarv now: from the icon, or by starting it a second time.</summary>
    public void Open()
    {
        if (!GoOnWithFirstStart())
        {
            Island.Open();
        }
    }

    public async void Quit()
    {
        if (_isQuitting)
        {
            return;
        }

        _isQuitting = true;
        IsQuitting?.Invoke();
        _parts.Settings.Changed -= OnSettings;
        _icon.Dispose();
        _firstStart?.Window.Close();
        _settingsWindow?.Window.Close();
        try
        {
            await _teacher.DisposeAsync();
            await _parts.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception e)
        {
            _log.Fault(e);
        }

        _log.Note(LogNote.Quit);
        Island.Dispose();
        Application.Current.Exit();
    }

    private void OnSettings(SarvSettings now)
    {
        _parts.Key.Shortcut = now.Shortcut;
        Island.Window.DispatcherQueue.Queue(() => _icon.Ink = PenColours.Read(now.PenColour));
    }

    private void Do(IslandAction action)
    {
        switch (action)
        {
            case IslandAction.Settings:
                Show(null);
                break;
            case IslandAction.Connect:
            case IslandAction.SwitchAi:
                Show(SettingsPage.Ai);
                break;
            case IslandAction.AllowMicrophone:
            case IslandAction.SetUpSpeech:
                Show(SettingsPage.Voice);
                break;
            case IslandAction.Save:
                break; // part B: SavedDrawing.FromAsync into the folder for saved drawings
        }
    }

    /// <param name="page">Null for wherever it is, or the first page.</param>
    private void Show(SettingsPage? page)
    {
        // Settings make sense once the first start has asked who uses Sarv.
        if (_firstStart is not null || (_parts.Settings.Current.Age == AgeBand.NotAsked && GoOnWithFirstStart()))
        {
            _firstStart?.Window.Activate();
            return;
        }

        if (_settingsWindow is null)
        {
            var window = new SettingsWindow(_settings, _parts);
            window.Window.Closed += (_, _) => _settingsWindow = null;
            window.Pages.Emptied += isAllGone =>
            {
                _teacher.Clear();
                _firstStart?.Window.Close();
                if (isAllGone)
                {
                    window.Window.Close();
                    GoOnWithFirstStart();
                }
                else
                {
                    // What is left stands here. The first start comes when the student wants Sarv the next time.
                    window.Show(SettingsPage.Privacy);
                }
            };
            _settingsWindow = window;
            page ??= SettingsPage.Ai;
        }

        if (page is { } wanted)
        {
            _settingsWindow.Show(wanted);
        }

        _settingsWindow.Window.Activate();
    }
}
