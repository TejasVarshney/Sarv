using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Dispatching;
using Sarv.Board.Pictures;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Ink;
using Sarv.Windows;

namespace Sarv.Board;

/// <summary>
/// The blackboard on the screen. The board itself and its window belong to the thread of the windows, so the calls that
/// change them are queued there, in turn. A thread of its own lays the blocks out, moves the pen and draws; it sleeps
/// while nothing changes.
/// </summary>
public sealed partial class BoardStage : IBoardStage
{
    private readonly Func<Action, bool> _onUi;
    private readonly ISettingsStore _settings;
    private readonly TimeProvider _time;
    private readonly Func<BoardWords, IBoardWindow> _makeWindow;
    private readonly AutoResetEvent _wake = new(false);
    private readonly ITimer _alarm;
    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _jobs = [];

    // Only the thread of the windows changes these. Any may read which board and which window there are.
    private volatile Blackboard _board;
    private BoardTools _tools;
    private volatile IBoardWindow? _window;
    private bool _isInSteps;

    /// <summary>Ends the search for pictures of this board when another takes its place.</summary>
    private volatile CancellationTokenSource _searching = new();

    /// <summary>The blocks whose picture is looked for just now, and for what. Only the thread of the windows uses it.</summary>
    private readonly Dictionary<string, (string For, CancellationTokenSource Ends)> _searches = [];

    private readonly object _gate = new();
    private readonly List<Writing> _writing = [];

    /// <summary>Pictures of the screen that the student wants, until they are made.</summary>
    private readonly List<Keeping> _keeping = [];
    private BoardState _state;
    private Showing _showing;
    private MonitorInfo? _monitor;
    private IBoardSurface? _surface;

    /// <summary>The window is where it should be.</summary>
    private bool _canDraw;

    /// <summary>It was not on the screen before, so it has to appear.</summary>
    private bool _isFresh;
    private bool _hasMotion = true;
    private Chalk _chalk;
    private ScreenPicture? _from;

    /// <summary>What the student is doing, always of the same moment as the state of the board.</summary>
    private BoardHand _hand;

    /// <summary>The newest call that opens the board, until it is open. An older one has no say any more.</summary>
    private object? _opening;

    /// <summary>The block that the view is to go to, although no hand writes it.</summary>
    private string? _toShow;

    /// <summary>The first frame, for all calls that wait for it.</summary>
    private TaskCompletionSource? _first;
    private Guid? _answer;
    private bool _lost;
    private bool _repaint;
    private TimeSpan _notBefore;
    private bool _stopping;

    /// <param name="ui">Of the thread of the windows.</param>
    public BoardStage(DispatcherQueue ui, ISettingsStore settings, TimeProvider time)
        : this(action => ui.TryEnqueue(() => action()), settings, time, words => new BlackboardWindow(words))
    {
    }

    internal BoardStage(Func<Action, bool> onUi, ISettingsStore settings, TimeProvider time, Func<BoardWords, IBoardWindow> makeWindow)
    {
        (_onUi, _settings, _time, _makeWindow) = (onUi, settings, time, makeWindow);
        _chalk = ChalkOf(settings.Current);

        // Nobody knows the size of the window yet. An empty board gets it when it is opened.
        _board = Fresh(new(1536, 960));
        _state = _board.State;
        View = new(time);
        _tools = Equip(_board, BoardTool.Select);
        _hand = _tools.Hand;
        _board.Changed += OnBoardChanged;
        View.StartAt(_state.Page);
        View.Changed += Wake;
        _settings.Changed += OnSettingsChanged;
        _alarm = time.CreateTimer(_ => Wake(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _thread = new Thread(Run) { IsBackground = true, Name = "Sarv blackboard" };
        _thread.Start();
    }

    private enum Showing
    {
        Closed,
        Opening,
        Open,
        Closing,
    }

    public event Action? Changed;

    /// <summary>Another frame was drawn. Comes on the drawing thread, and only checks need it.</summary>
    public event Action? Painted;

    public required BoardWords Words { get; init; }

    /// <summary>Without one, a picture is only said in words.</summary>
    public IPictureFinder? PictureFinder { get; init; }

    /// <summary>Writes the boards to the disk. Without one, they last as long as the program.</summary>
    public BoardKeeper? Keeper { get; init; }

    public Func<Task>? EndsAnswer { private get; set; }

    /// <summary>Gets the handle of the window before anybody can see it. Comes on the thread of the windows.</summary>
    public Action<nint>? WindowMade { get; init; }

    /// <summary>
    /// A closed board keeps what is on the graphics card for so long, because students often come back soon. Only checks
    /// make it shorter.
    /// </summary>
    public TimeSpan KeepsGraphics { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Whether the window asks for the front and the keyboard. Only checks leave that out, while the owner works.</summary>
    public bool AsksForFront { get; init; } = true;

    public bool IsOpen
    {
        get
        {
            lock (_gate)
            {
                return _showing == Showing.Open;
            }
        }
    }

    public MonitorInfo? Monitor
    {
        get
        {
            lock (_gate)
            {
                return _showing == Showing.Open ? _monitor : null;
            }
        }
    }

    public BoardSight Sight
    {
        get
        {
            BoardState state;
            lock (_gate)
            {
                state = _state;
            }

            return new(state.Id, state.Title, [.. state.Blocks.Select(b => (b.Id, b.By, b.Content))], state.Talk);
        }
    }

    public bool OwnsEscape => !IsComposing && IsOpen && _window is { OwnsEscape: true };

    public bool IsComposing => IsOpen && _window is { IsComposing: true };

    public bool CanKeepScreen
    {
        get
        {
            lock (_gate)
            {
                return _from is not null;
            }
        }
    }

    public ScreenPicture? OpenedFrom
    {
        get
        {
            ScreenPicture? from;
            lock (_gate)
            {
                from = _showing == Showing.Open && IsEmpty(_state) && _state.Talk.All(t => t.IsStudent) ? _from : null;
            }

            return from is not null && _window is { IsUnderOthers: false } ? from : null;
        }
    }

    /// <summary>The board of this run. Change it only on the thread of the windows; its state can be read on any.</summary>
    public Blackboard Current => _board;

    public BoardView View { get; }

    private bool FindsPictures => PictureFinder is not null && _settings.Current.Pictures;

    private TimeSpan Now => _time.GetElapsedTime(0);

    /// <summary>
    /// Makes the window, and reads the font for formulas. Nothing can be seen of it. The graphics card is left alone: that
    /// would hold 70 MB on days without a board, and save less than 0.1 s once. It never fails: what is wrong is said when
    /// somebody wants the board.
    /// </summary>
    [SuppressMessage("Design", "CA1031", Justification = "Opening tries the same again, and tells.")]
    public async Task GetReadyAsync()
    {
        try
        {
            var monitor = Monitors.All().First(m => m.IsPrimary);
            await OnUiAsync(() => Window().GetReadyAsync(monitor));
            await Task.Run(BlockMaker.GetReady);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"The blackboard could not get ready: {e}");
        }
    }

    public async Task OpenAsync(MonitorInfo monitor, ScreenPicture? from, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var opening = new object();
        Task first;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_stopping, this);
            _first ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            first = _first.Task;
            (_opening, _from) = (opening, from);
            _isFresh |= _showing == Showing.Closed;
            if (_showing != Showing.Open)
            {
                _showing = Showing.Opening;
            }

            // Nothing may be drawn for the new place while the window is at the old one.
            (_canDraw, _repaint, _notBefore) = (false, true, default);
        }

        Tell();
        try
        {
            await OnUiAsync(() => ShowAsync(monitor, opening)).WaitAsync(ct);
            await first.WaitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            GiveUp(opening, null);
            throw;
        }
        catch (Exception e)
        {
            GiveUp(opening, e);
            throw;
        }
    }

    public void KeepScreen()
    {
        ScreenPicture from;
        Keeping keeping;
        lock (_gate)
        {
            if (_from is null)
            {
                return;
            }

            (from, _from, keeping) = (_from, null, new(_state.Id));
            _keeping.Add(keeping);
        }

        Tell();
        _ = KeepAsync(from, keeping);
    }

    public Task WriteAsync(Guid answer, ScriptCommand command, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        if (!Blackboard.IsBlock(command is Change change ? change.To : command))
        {
            Trace.TraceWarning($"Left out on the blackboard: {command.GetType().Name}");
            return Task.CompletedTask;
        }

        var writing = new Writing();
        lock (_gate)
        {
            if (_stopping)
            {
                return Task.CompletedTask;
            }

            if (_answer != answer)
            {
                _answer = answer;
                FinishWriting();
                View.FollowAgain();
            }

            _writing.Add(writing);
        }

        var cancelling = ct.Register(() =>
        {
            lock (_gate)
            {
                writing.IsFinished = true;
            }

            writing.Done.TrySetResult();
            Wake();
        });
        _ = writing.Done.Task.ContinueWith(_ => cancelling.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        if (!OnUi(() => Put(writing, answer, command)))
        {
            writing.Done.TrySetResult();
        }

        return writing.Done.Task;
    }

    public void AddTalk(TalkLine line) => OnUi(() => _board.AddTalk(line));

    public void Undo() => OnUi(() =>
    {
        if (!_tools.BringTextBack())
        {
            _board.Undo();
        }
    });

    public void StartNew()
    {
        lock (_gate)
        {
            _from = null;
            FinishWriting();
        }

        OnUi(() =>
        {
            Show(Fresh(WindowSize() ?? _board.State.Page));
            KeepNow();
        });
        Tell();
    }

    public void Close()
    {
        lock (_gate)
        {
            if (_showing is Showing.Closed or Showing.Closing)
            {
                return;
            }

            if (_canDraw)
            {
                (_showing, _from, _list, _asksHow) = (Showing.Closing, null, null, false);
                EndOpening();
                FinishWriting();
            }
            else
            {
                // What cannot be seen yet has nothing to fade.
                BeClosed();
            }
        }

        Leave();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_stopping)
            {
                return;
            }

            _stopping = true;
            BeClosed(new ObjectDisposedException(nameof(BoardStage)));
        }

        _settings.Changed -= OnSettingsChanged;
        _searching.Cancel();
        Wake();
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join();
        }

        _alarm.Dispose();
        OnUi(() =>
        {
            _tools.Finish();
            _window?.Dispose();
        });
    }

    /// <summary>Takes the graphics card away, as Windows does when it resets it. Everything is drawn again.</summary>
    public void LoseGraphics()
    {
        lock (_gate)
        {
            _lost = true;
        }

        Wake();
    }

    private static Chalk ChalkOf(SarvSettings settings) => settings.LightBoard ? Chalk.Light : Chalk.Dark;

    private static SizeD SizeOf(MonitorInfo monitor) => new(monitor.Bounds.Width / monitor.Scale, monitor.Bounds.Height / monitor.Scale);

    private Blackboard Fresh(SizeD page) => new(new(Guid.NewGuid(), "", _time.GetUtcNow(), page, [], [], []));

    private void Wake() => _wake.Set();

    [SuppressMessage("Design", "CA1031", Justification = "A fault in a listener must not end the drawing thread.")]
    private void Tell()
    {
        OnUi(OfferButtons);
        try
        {
            Changed?.Invoke();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"A listener to the blackboard failed: {e}");
        }
    }

    /// <summary>Everything that is being written is whole at once. Call it with the lock.</summary>
    private void FinishWriting()
    {
        foreach (var writing in _writing)
        {
            writing.IsFinished = true;
            writing.Done.TrySetResult();
        }
    }

    private void OnSettingsChanged(SarvSettings settings)
    {
        // When two threads save at once, the news of the older one can come last. So what it says is not used.
        OnUi(StopSearches);
        lock (_gate)
        {
            var chalk = ChalkOf(_settings.Current);
            if (_chalk == chalk)
            {
                return;
            }

            _chalk = chalk;
        }

        OnUi(() =>
        {
            if (_window is not null)
            {
                _window.Chalk = ChalkOf(_settings.Current);
            }
        });
        Wake();
    }

    /// <param name="why">Null when whoever asked for it wants it no more.</param>
    private void GiveUp(object opening, Exception? why)
    {
        lock (_gate)
        {
            // A board that was open before stays. Its window is on the way, and then it is drawn again.
            if (_opening != opening || (why is null && _showing == Showing.Open))
            {
                return;
            }

            BeClosed(why);
        }

        Leave();
    }

    /// <summary>What goes with closing the board, without the lock: the window goes, and nothing that the student did is left in it.</summary>
    private void Leave()
    {
        HideAfterDrawing();
        OnUi(() =>
        {
            _tools.Finish();
            KeepNow();
        });
        Tell();
    }

    /// <summary>The one way to be closed, so that nothing of the student's screen is kept by mistake. Call it with the lock.</summary>
    /// <param name="why">What those who wait for the board get. Null when it was only closed again.</param>
    private void BeClosed(Exception? why = null)
    {
        (_showing, _canDraw, _from, _list, _asksHow) = (Showing.Closed, false, null, null, false);
        EndOpening(why);
        FinishWriting();
    }

    /// <summary>Nobody waits for the board any more. Call it with the lock.</summary>
    private void EndOpening(Exception? why = null)
    {
        if (why is null)
        {
            _first?.TrySetResult();
        }
        else
        {
            _first?.TrySetException(why);
        }

        (_opening, _first) = (null, null);
    }

    /// <summary>
    /// A frame that is still being drawn sets the opacity of the window at its end. Hidden before that, the window would
    /// show the old picture when it is opened again.
    /// </summary>
    private void HideAfterDrawing()
    {
        _jobs.Enqueue(HideWhenClosed);
        Wake();
    }

    /// <summary>Call it on the drawing thread.</summary>
    private void HideWhenClosed() => OnUi(() =>
    {
        lock (_gate)
        {
            // By now somebody may have opened it again.
            if (_showing != Showing.Closed)
            {
                return;
            }
        }

        _window?.Hide();
        ClearList();
        ClearChoice();
    });

    // What follows runs on the thread of the windows.

    /// <returns>False when that thread has ended.</returns>
    [SuppressMessage("Design", "CA1031", Justification = "WinUI ends the whole program when something queued meets a fault.")]
    private bool OnUi(Action action) => _onUi(() =>
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"The blackboard met a fault: {e}");
        }
    });

    [SuppressMessage("Design", "CA1031", Justification = "Whoever waits gets it.")]
    private Task OnUiAsync(Func<Task> action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_onUi(async () =>
        {
            try
            {
                await action();
                done.TrySetResult();
            }
            catch (Exception e)
            {
                done.TrySetException(e);
            }
        }))
        {
            done.SetException(new ObjectDisposedException(nameof(BoardStage)));
        }

        return done.Task;
    }

    /// <summary>For what nobody waits for.</summary>
    private void Later(Func<Task> action) => OnUiAsync(action).ContinueWith(
        t => Trace.TraceError($"The blackboard met a fault: {t.Exception}"), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    private IBoardWindow Window()
    {
        if (_window is not null)
        {
            return _window;
        }

        ObjectDisposedException.ThrowIf(_stopping, this);
        var window = _makeWindow(Words);
        WindowMade?.Invoke(window.Handle);
        window.MonitorChanged += () => OnUi(OnMonitorChanged);
        window.CloseAsked += Close;
        window.ListAsked += () =>
        {
            if (!HideList())
            {
                ShowList(ListedAtFirst);
            }
        };
        window.MoreAsked += () => ShowList(_most + ListedAtFirst);
        window.Chosen += chosen => Later(() => ChooseAsync(chosen));
        window.KeepScreenAsked += KeepScreen;
        window.NewAsked += () => Later(StartNewAsync);
        window.ExportAsked += AskHow;
        window.ExportChosen += Export;
        window.Surface.Lost += LoseGraphics;
        window.Chalk = _chalk;
        window.AsksForFront = AsksForFront;
        window.Tools = _tools;
        lock (_gate)
        {
            _surface = window.Surface;
        }

        return _window = window;
    }

    private async Task ShowAsync(MonitorInfo monitor, object opening)
    {
        lock (_gate)
        {
            if (_opening != opening)
            {
                return;
            }
        }

        try
        {
            var window = Window();
            OfferButtons();
            if (_board.State is { Blocks.Count: 0, Strokes.Count: 0, Talk.Count: 0 } empty && empty.Page != SizeOf(monitor))
            {
                // Still the same board: an AI may be told of it already.
                Show(new Blackboard(empty with { Page = SizeOf(monitor) }));
            }

            await window.ShowAsync(monitor);
            lock (_gate)
            {
                if (_opening == opening)
                {
                    (_monitor, _canDraw, _hasMotion) = (window.Monitor, true, window.HasMotion);
                    View.HasMotion = _hasMotion;
                    View.Resize(SizeOf(_monitor));
                    Wake();
                    return;
                }
            }
        }
        catch (Exception e)
        {
            // Here, because whoever asked may have stopped waiting.
            GiveUp(opening, e);
            throw;
        }

        HideAfterDrawing();
    }

    private SizeD? WindowSize()
    {
        lock (_gate)
        {
            return _monitor is { } monitor ? SizeOf(monitor) : null;
        }
    }

    private void OnMonitorChanged()
    {
        lock (_gate)
        {
            if (!_canDraw)
            {
                return;
            }

            _monitor = _window!.Monitor;
            _repaint = true;
            View.Resize(SizeOf(_monitor));
        }

        Wake();
        Tell();
    }

    /// <summary>A button goes with what it is for. While the board fades out, all stay as they are.</summary>
    private void OfferButtons()
    {
        bool can;
        lock (_gate)
        {
            if (_showing == Showing.Closing)
            {
                return;
            }

            can = _from is not null;
        }

        if (_window is not null)
        {
            _window.CanKeepScreen = can;
            _window.CanExport = Exports is not null && !IsEmpty(_board.State);
        }
    }

    /// <summary>What was written lately waits for no pause any more.</summary>
    private void KeepNow() => _ = Keeper?.FlushAsync();

    /// <summary>Puts another board in the place of this one.</summary>
    private void Show(Blackboard board)
    {
        // What the student is doing belongs to the board they do it on.
        _tools.Detach();
        var left = _board;
        if (board.State.Id != left.State.Id)
        {
            _searching.Cancel();
            _searching = new();
            _searches.Clear();
        }

        left.Changed -= OnBoardChanged;
        _board = board;
        _tools.Changed -= OnHandChanged;
        _tools = Equip(board, _tools.Tool);
        _window?.Tools = _tools;
        board.Changed += OnBoardChanged;
        View.StartAt(board.State.Page);
        Publish(() =>
        {
            ForgetWritten();
            foreach (var keeping in _keeping.Where(k => k.Board == left.State.Id))
            {
                keeping.Left = left;
            }
        });
    }

    /// <summary>Names of blocks begin again on every board, so nothing may stay of the old one. Call it with the lock.</summary>
    private void ForgetWritten()
    {
        foreach (var writing in _writing.FindAll(w => w.Id is not null))
        {
            _writing.Remove(writing);
            writing.Done.TrySetResult();
        }

        _toShow = null;
    }

    private void OnBoardChanged()
    {
        if (!_isInSteps)
        {
            Publish(null);
        }
    }

    private void Publish(Action? together)
    {
        FollowPictures();
        lock (_gate)
        {
            together?.Invoke();
            (_state, _hand) = (_board.State, _tools.Hand);
        }

        Keeper?.Keep(_board.State);
        Wake();
        Tell();
    }

    /// <summary>Makes several changes that are seen as one.</summary>
    /// <param name="together">What the drawing thread must hear of at the same time.</param>
    private void InOne(Action changes, Action? together = null)
    {
        _isInSteps = true;
        try
        {
            changes();
        }
        finally
        {
            _isInSteps = false;
            Publish(together);
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "One block that the board refuses must not stop the lesson.")]
    private void Put(Writing writing, Guid answer, ScriptCommand command)
    {
        try
        {
            // What nobody will look for is said in words.
            var content = command is Change change ? change.To : command;
            content = content is Picture picture && !FindsPictures ? new BoardText(BoardTextKind.Note, picture.Caption) : content;
            string? id = null;
            BoardBlock? before = null;

            // Without its writing, the block would be shown whole first.
            InOne(() =>
            {
                if (command is Change { Block: var changed })
                {
                    before = _board.State.Blocks.FirstOrDefault(b => b.Id == changed) ?? throw new ArgumentException($"there is no block {changed} to change");
                    _board.Replace(changed, content, Writer.Teacher);
                    id = changed;
                }
                else
                {
                    id = _board.Add(answer, Writer.Teacher, content).Id;
                }
            }, () => (writing.Id, writing.Board, writing.Content, writing.Before) = (id, _board.State.Id, content, before));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"Left out on the blackboard: {e.Message}");
            lock (_gate)
            {
                _writing.Remove(writing);
            }

            writing.Done.TrySetResult();
        }
    }

    /// <summary>
    /// Every picture that a block on the board waits for is looked for, and no other. So whoever changes a block, takes it
    /// away or brings it back need not think of it. When pictures are switched off, the captions become notes.
    /// </summary>
    private void FollowPictures()
    {
        var waiting = _board.State.Blocks.Where(b => b is { Content: Picture, Picture: null }).ToDictionary(b => b.Id, b => (Picture)b.Content);
        foreach (var (id, search) in _searches.ToList())
        {
            if (!FindsPictures || !waiting.TryGetValue(id, out var wanted) || wanted.Search != search.For)
            {
                _searches.Remove(id);
                search.Ends.Cancel();
            }
        }

        // Its changes are seen together with the one that led here.
        var wasInSteps = _isInSteps;
        _isInSteps = true;
        try
        {
            foreach (var (id, wanted) in waiting)
            {
                if (!FindsPictures)
                {
                    _board.GiveUpPicture(id, wanted);
                }
                else if (!_searches.ContainsKey(id))
                {
                    var ends = CancellationTokenSource.CreateLinkedTokenSource(_searching.Token);
                    _searches[id] = (wanted.Search, ends);
                    _ = FindAsync(id, wanted, ends);
                }
            }
        }
        finally
        {
            _isInSteps = wasInSteps;
        }
    }

    /// <summary>The student switched pictures off.</summary>
    private void StopSearches()
    {
        if (_searches.Count > 0 && !FindsPictures)
        {
            Publish(null);
        }
    }

    /// <summary>Nobody waits for it.</summary>
    [SuppressMessage("Design", "CA1031", Justification = "Whatever went wrong, the caption says what the picture would show.")]
    private async Task FindAsync(string id, Picture wanted, CancellationTokenSource ends)
    {
        var ct = ends.Token;
        PictureData? found = null;
        try
        {
            found = await Task.Run(() => PictureFinder!.FindAsync(wanted.Search, wanted.Caption, ct), ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!ct.IsCancellationRequested)
            {
                Trace.TraceError($"Looking for a picture failed: {e}");
            }
        }

        OnUi(() =>
        {
            using var over = ends;
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _searches.Remove(id);
            if (found is null)
            {
                _board.GiveUpPicture(id, wanted);
            }
            else
            {
                _board.SetPicture(id, wanted, found);
            }
        });
    }

    /// <summary>
    /// The AI must not be told of a block that nobody sees, and no undo may bring it back. Of a change, the block is there
    /// again as it was.
    /// </summary>
    private void TakeBack(Writing writing)
    {
        if (_board.State.Id == writing.Board)
        {
            _ = writing.Before is { } before ? _board.TakeBack(writing.Id!, writing.Content!, before) : _board.Forget(writing.Id!);
        }

        writing.Done.TrySetResult();
    }

    [SuppressMessage("Design", "CA1031", Justification = "Nobody waits for it, so it is written down.")]
    private async Task KeepAsync(ScreenPicture from, Keeping keeping)
    {
        try
        {
            var png = await from.FullPng.ConfigureAwait(false);
            await OnUiAsync(() =>
            {
                Put(new(png, (int)from.Monitor.Bounds.Width, (int)from.Monitor.Bounds.Height, "", null), keeping);
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"The picture of the screen could not be kept: {e}");
            lock (_gate)
            {
                if (_showing == Showing.Open && _state.Id == keeping.Board)
                {
                    _from ??= from;
                }
            }

            Tell();
        }
        finally
        {
            lock (_gate)
            {
                _keeping.Remove(keeping);
            }

            keeping.Done.TrySetResult();
        }
    }

    /// <summary>By now another board may be in the place of the one that the student wanted it on.</summary>
    private void Put(PictureData screen, Keeping keeping)
    {
        lock (_gate)
        {
            if (!_keeping.Contains(keeping))
            {
                // Everything was deleted meanwhile.
                return;
            }
        }

        if (_board.State.Id == keeping.Board)
        {
            string? added = null;
            InOne(() => added = AddTo(_board), () => _toShow = added);
        }
        else if (keeping.Left is { } left)
        {
            AddTo(left);
            Keeper?.Keep(left.State);
            KeepNow();
        }

        string AddTo(Blackboard board)
        {
            var content = new Picture(Words.Screen, Words.Screen);
            var block = board.Add(default, Writer.Student, content);
            board.SetPicture(block.Id, content, screen);
            return block.Id;
        }
    }

    /// <summary>A picture of the screen that is on its way to a board.</summary>
    private sealed class Keeping(Guid board)
    {
        public Guid Board => board;

        /// <summary>That board, once it is not the one on the screen any more.</summary>
        public Blackboard? Left { get; set; }

        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>A block that is being written.</summary>
    private sealed class Writing
    {
        /// <summary>Its name, once it is on the board.</summary>
        public string? Id { get; set; }

        /// <summary>The board that it is on.</summary>
        public Guid Board { get; set; }

        /// <summary>What is written, once it is on the board.</summary>
        public ScriptCommand? Content { get; set; }

        /// <summary>The block as it was, when it is written anew.</summary>
        public BoardBlock? Before { get; set; }

        /// <summary>How long that is wiped off before the hand begins. None when nobody saw it. Only the drawing thread uses it.</summary>
        public TimeSpan Wiping { get; set; }

        /// <summary>It is to be whole at once.</summary>
        public bool IsFinished { get; set; }

        /// <summary>When the hand came to it, with the duster or the chalk. Only the drawing thread uses it.</summary>
        public TimeSpan? Started { get; set; }

        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
