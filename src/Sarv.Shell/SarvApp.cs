using System.Diagnostics;
using Microsoft.UI.Xaml;
using Sarv.Board;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Overlay;
using Sarv.Shell.FirstStart;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Sarv.Shell.Settings;
using Sarv.Windows;

namespace Sarv.Shell;

/// <summary>The running app: the island, the icon, the windows, and the teacher behind them. Belongs to the app's own thread.</summary>
internal sealed class SarvApp
{
    /// <summary>An agent has 5 seconds to end by itself before it is ended.</summary>
    private static readonly TimeSpan ClosingLimit = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ForgettingLimit = TimeSpan.FromSeconds(5), OpeningLimit = TimeSpan.FromSeconds(15), SavingLimit = TimeSpan.FromSeconds(20);

    private readonly Parts _parts;
    private readonly SarvFolders _folders;
    private readonly SettingsLogic _settings;
    private readonly AppLog _log;
    private readonly TutorGate _gate;
    private readonly Teacher _teacher;
    private readonly TrayIcon _icon;
    private readonly QuietNotices _notices;
    private SettingsWindow? _settingsWindow;
    private FirstStartWindow? _firstStart;
    private bool _isDrawn;
    private bool _startsWithWindows;
    private Task _saving = Task.CompletedTask;
    private string? _lastSaved;
    private bool _isQuitting;

    /// <summary>Two threads can save settings at once, and each then follows them.</summary>
    private readonly Lock _following = new();

    public SarvApp(Parts parts, SarvFolders folders, AppLog log, IDesktop desktop)
    {
        (_parts, _folders, _log) = (parts, folders, log);
        _settings = new(parts.Settings, parts.Secrets, parts.Checks, folders);
        _gate = new(parts.Tutor, parts.Settings);
        _teacher = parts.MakeTeacher(_gate);
        _teacher.Changed += log.Follow;
        _teacher.Recorded += log.Recorded;
        _teacher.BoardOpened += log.BoardOpened;
        _teacher.BoardClosed += () => log.Note(LogNote.BoardClosed);
        _teacher.Remembered += problem => SayWhenQuiet(new(problem is null ? Texts.Get(Text.Remembered) : Texts.Get(Text.NotSaved, problem), CanShowFile: false));
        parts.Key.Shortcut = parts.Settings.Current.Shortcut;
        parts.Key.Paused = true;
        _startsWithWindows = parts.Settings.Current.StartWithWindows;

        var monitor = desktop.MonitorAtPointer() ?? Monitors.All().First(m => m.IsPrimary);
        Island = new(new(monitor), new(_teacher, parts.Stage, parts.Board, parts.Settings, desktop, Do), TimeProvider.System);
        Island.TypingBegan += GetTheAiReady;
        _notices = new(
            () => _teacher.View.State != TeacherState.Idle || Island.IsTyping,
            notice =>
            {
                if (!_isQuitting)
                {
                    Island.Say(notice);
                }
            },
            TimeProvider.System);

        _icon = new(PenColours.Read(parts.Settings.Current.PenColour));
        _icon.OpenWanted += Open;
        _icon.QuitWanted += Quit;
        _icon.PauseChanged += () =>
        {
            FollowPause();
            if (_icon.IsPaused)
            {
                _teacher.Stop();
            }

            _log.Note(_icon.IsPaused ? LogNote.Paused : LogNote.GoesOn);
        };
        parts.Settings.Changed += OnSettings;

        // The key loads the speech model. Before this moment it would end up on the slow graphics card.
        Graphics.LetTheDriverChooseAgainOnceDrawn(() =>
        {
            _isDrawn = true;
            FollowPause();
            log.Note(LogNote.Ready);
            GetTheBoardReady();
        });
    }

    /// <summary>From here on a new copy may start.</summary>
    public event Action? IsQuitting;

    public IslandPresenter Island { get; }

    public Teacher Teacher => _teacher;

    /// <summary>For checks.</summary>
    public ISpeechRecognizer Recognizer => _parts.Recognizer;

    /// <summary>The island is on the screen, and the key works from now on.</summary>
    public bool IsReady => _isDrawn;

    public TrayIcon Icon => _icon;

    public SlateWindow? OpenWindow => _firstStart?.Window ?? _settingsWindow?.Window;

    /// <summary>Goes on with the first start if it is not over yet.</summary>
    /// <returns>Whether there was something left of it.</returns>
    public bool GoOnWithFirstStart()
    {
        if (_firstStart is { } open)
        {
            open.Window.ComeToFront();
            return true;
        }

        var logic = new FirstStartLogic(_settings, AgeRules.IsAsked);
        if (logic.Step is null)
        {
            return false;
        }

        _firstStart = new(logic, _settings, _parts, _teacher, _gate);
        _firstStart.Window.Closed += (_, _) => _firstStart = null;
        _firstStart.Window.ComeToFront();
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

    /// <summary>For checks: as after the student said yes to deleting everything, but not the saved drawings.</summary>
    public void DeleteEverything()
    {
        Show(SettingsPage.Privacy);
        _ = _settingsWindow!.Pages.DeleteAsync(drawingsToo: false);
    }

    public async void Quit()
    {
        if (_isQuitting)
        {
            return;
        }

        _isQuitting = true;

        // What the student sees ends at once. The rest may take some seconds.
        try
        {
            Island.Window.AppWindow.Hide();
            IsQuitting?.Invoke();
            _parts.Settings.Changed -= OnSettings;
            _icon.Dispose();
            _firstStart?.Window.Close();
            _settingsWindow?.Window.Close();
        }
        catch (Exception e)
        {
            _log.Fault(e);
        }

        // Saving takes pictures of the screen, so the parts must still be there. The board changes no more after this.
        await Finish(_teacher.LetGoAsync, ForgettingLimit);
        await Finish(() => Task.WhenAll(_saving, _parts.KeepBoards(true)), SavingLimit);
        await Finish(async () =>
        {
            await _teacher.DisposeAsync();
            await _parts.DisposeAsync();
        }, ClosingLimit);

        _log.Note(LogNote.Quit);
        Island.Dispose();
        Application.Current.Exit();
    }

    /// <summary>Whatever goes wrong here must not keep the rest from ending.</summary>
    private async Task Finish(Func<Task> act, TimeSpan limit)
    {
        try
        {
            await act().WaitAsync(limit);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Fault(e);
        }
    }

    /// <param name="news">Not used: of two that were saved at once, the older one can come last.</param>
    private void OnSettings(SarvSettings news)
    {
        lock (_following)
        {
            var now = _parts.Settings.Current;
            _parts.Key.Shortcut = now.Shortcut;
            if (now.StartWithWindows != _startsWithWindows)
            {
                _startsWithWindows = now.StartWithWindows;
                if (_folders.AreReal)
                {
                    Safely.Do(() => StartWithWindows.Set(now.StartWithWindows));
                }
            }
        }

        Island.Window.DispatcherQueue.Queue(() => _icon.Ink = PenColours.Read(_parts.Settings.Current.PenColour));
    }

    private void FollowPause() => _parts.Key.Paused = _icon.IsPaused || !_isDrawn;

    /// <summary>Whoever clicks to type asks in a moment. Whoever holds the key gets the same from the teacher.</summary>
    private void GetTheAiReady() => _ = Task.Run(async () =>
    {
        try
        {
            await _gate.PrepareAsync(_parts.Board.IsOpen, default);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The question will say so.
            Trace.TraceWarning($"Getting ready failed: {e}");
        }
    });

    /// <summary>Not at the start, and not during an answer: the whole app waits a moment for the window.</summary>
    private async void GetTheBoardReady()
    {
        try
        {
            await QuietMoment.ComesAsync(() => _teacher.View.State is not (TeacherState.Idle or TeacherState.Problem), TimeProvider.System);
            if (!_isQuitting)
            {
                await _parts.GetBoardReady();
                _log.Note(LogNote.BoardIsReady);

                // There is nothing to keep yet. This removes what was being written when the PC went off.
                await _parts.KeepBoards(false);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Fault(e);
        }
    }

    public void Save()
    {
        if (_saving.IsCompleted && !_isQuitting && _parts.Stage.Items is { Count: > 0 } items)
        {
            _saving = SaveAsync(items);
        }
    }

    private async Task SaveAsync(IReadOnlyList<DrawnItem> items)
    {
        try
        {
            var colour = _parts.Settings.Current.PenColour;
            var saved = await new Saving(_folders.Saved).SaveAsync(
                items, Monitors.All(), _parts.Screen, DateTimeOffset.Now, (page, scale) => SavedPicture.Make(page, colour, scale));
            _lastSaved = saved.Path;
            if (!_isQuitting)
            {
                Island.Say(new(saved.Message, CanShowFile: saved.Path is not null));
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Fault(e);
        }
    }

    /// <summary>Comes on any thread.</summary>
    public void SayBoardIsNotKept(string why) => SayWhenQuiet(new(why, CanShowFile: false));

    /// <summary>Comes on any thread.</summary>
    public void SayExported(Exported exported) => Island.Window.DispatcherQueue.Queue(() =>
    {
        if (exported.Path is { } path)
        {
            _lastSaved = path;
        }

        SayWhenQuiet(new(exported.Message, CanShowFile: exported.Path is not null));
    });

    /// <summary>For what comes mostly in the middle of a lesson. While the student types, it would not be seen.</summary>
    private void SayWhenQuiet(IslandNotice notice) => Island.Window.DispatcherQueue.Queue(async () =>
    {
        try
        {
            await _notices.SayAsync(notice);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Fault(e);
        }
    });

    private async Task ShowBoardsAsync()
    {
        try
        {
            await _teacher.MakeWayForBoardAsync();
            using var limit = new CancellationTokenSource(OpeningLimit);
            await _parts.ShowBoards(Island.Window.Monitor, limit.Token);
            _log.Note(LogNote.BoardsOpened);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Fault(e);
            Island.Say(new(Texts.Get(Text.BoardUnavailable), CanShowFile: false));
        }
    }

    /// <param name="savedToo">The saved drawings and boards are to go as well, so nothing more is saved.</param>
    private async Task LetGoAsync(bool savedToo)
    {
        await Finish(_teacher.LetGoAsync, ForgettingLimit);
        await Finish(() => _saving, SavingLimit);
        await Finish(() => _parts.Speech.StopAsync(), ForgettingLimit);

        // Without an answer in time, the tutor forgets everything before it sends anything again.
        using var limit = new CancellationTokenSource(ForgettingLimit);
        await Finish(() => _parts.Forget(limit.Token), ForgettingLimit);

        // All this took some seconds, in which the student may have opened a board again.
        await Finish(_teacher.LetGoAsync, ForgettingLimit);
        if (!savedToo)
        {
            await Finish(() => _parts.KeepBoards(false), SavingLimit);
        }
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
                Save();
                break;
            case IslandAction.Boards:
                _ = ShowBoardsAsync();
                break;
            case IslandAction.ShowInFolder when _lastSaved is { } saved:
                Build.ShowInFolder(saved);
                break;
        }
    }

    /// <param name="page">Null for wherever it is, or the first page.</param>
    private void Show(SettingsPage? page)
    {
        // Settings make sense once the first start has asked who uses Sarv.
        if (_firstStart is not null || (_parts.Settings.Current.Age == AgeBand.NotAsked && GoOnWithFirstStart()))
        {
            _firstStart?.Window.ComeToFront();
            return;
        }

        if (_settingsWindow is null)
        {
            var window = new SettingsWindow(_settings, _parts);
            window.Window.Closed += (_, _) => _settingsWindow = null;
            window.Pages.LetGo = LetGoAsync;
            window.Pages.Emptied += isAllGone =>
            {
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

        _settingsWindow.Window.ComeToFront();
    }
}
