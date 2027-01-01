using System.Diagnostics;
using System.Threading.Channels;
using Sarv.Core.Ai;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Core.Speaking;

namespace Sarv.Core.Teaching;

/// <summary>Everything the teacher works with. Whoever made a part also disposes it.</summary>
public sealed record TeacherParts(
    ITalkKey Key, IMicrophone Microphone, ISpeechRecognizer Recognizer, IScreenReader Screen, IElementFinder Elements,
    ISpeaker Speaker, IDrawingStage Stage, IBoardStage Board, ITutor Tutor, ISettingsStore Settings, TimeProvider Time);

/// <summary>
/// Leads a question from the key press to the finished answer. Any thread may use it. What happens is handled one
/// thing after another on a loop of its own, so keys, buttons and answers never cross. At most one <see cref="Turn"/>
/// is current; whatever an older one still does is without effect.
/// </summary>
public sealed class Teacher : IAsyncDisposable
{
    private static readonly TimeSpan StillThinkingAfter = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TooSlowAfter = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan MicrophoneLimit = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ClosingLimit = TimeSpan.FromSeconds(3);

    /// <summary>The first time after a start, a slow graphics card needs some seconds.</summary>
    private static readonly TimeSpan OpeningLimit = TimeSpan.FromSeconds(15);

    /// <summary>For an AI that says more than that it wants the board. Breaking it off costs it its memory.</summary>
    private static readonly TimeSpan HandoverLimit = TimeSpan.FromMilliseconds(500);

    private readonly TeacherParts _parts;
    private readonly Channel<Action> _inbox = Channel.CreateUnbounded<Action>(new() { SingleReader = true });
    private readonly Task _loop;
    private Turn? _turn;
    private (string Text, bool GoesOn, BoardWish? Wish)? _lastQuestion;

    /// <summary>What Retry does.</summary>
    private Action? _again;

    /// <summary>
    /// What the student saw when they asked, for the offer of the board, and for asking again while nothing of the answer is
    /// on the board. It is let go of with the offer.
    /// </summary>
    private ScreenPicture? _asked;
    private bool _isBoardOpen;
    private bool _wereDrawingsHidden;
    private IReadOnlyList<string> _heardLast = [];
    private volatile TeacherView _view = new(TeacherState.Idle);

    // The tutor takes one question at a time, and needs a moment to stop an answer.
    private Task _asking = Task.CompletedTask;

    // Everything still under way, also of turns that are over. Changed only on the loop.
    private Task _working = Task.CompletedTask;

    public Teacher(TeacherParts parts)
    {
        _parts = parts;
        parts.Key.Happened += OnKey;
        parts.Key.EscapePressed += OnEscape;
        parts.Key.KeepsEscape = () => parts.Board.OwnsEscape;
        parts.Key.LeavesEscape = () => parts.Board.IsComposing;
        parts.Board.EndsAnswer = () => PostAsync(EndTurn);
        parts.Board.Changed += OnBoard;
        _loop = Task.Run(async () =>
        {
            await foreach (var next in _inbox.Reader.ReadAllAsync())
            {
                next();
            }
        });
    }

    public TeacherView View => _view;

    /// <summary>Raised in order, on the teacher's own thread.</summary>
    public event Action<TeacherView>? Changed;

    /// <summary>How loud the student is, from 0 to 1, while listening. Comes on the thread that records.</summary>
    public event Action<float>? Level;

    /// <summary>For the log: how long a recording was, and its loudest moment from 0 to 1. Comes on any thread.</summary>
    public event Action<TimeSpan, float>? Recorded;

    /// <summary>For the log: who wanted the board, and how long it took until it was there. Comes on any thread.</summary>
    public event Action<BoardWish, TimeSpan>? BoardOpened;

    /// <summary>For the log. Comes on the teacher's own thread.</summary>
    public event Action? BoardClosed;

    /// <summary>
    /// How the student wants every answer was saved. Or it could not be, and then this says why. Comes on any thread, in the
    /// middle of an answer.
    /// </summary>
    public event Action<string?>? Remembered;

    /// <summary>The student wants to type, or has to, because the microphone cannot be used.</summary>
    public event Action? TextBoxWanted;

    public void Ask(string typed)
    {
        if (!string.IsNullOrWhiteSpace(typed))
        {
            Post(() => Begin(typed.Trim(), goesOn: false, null));
        }
    }

    /// <summary>Stops listening, thinking or answering. What is drawn stays.</summary>
    public void Stop() => Post(EndTurn);

    /// <summary>
    /// Asks the last question again, about the screen as it is now, or opens the board that did not come. On a board that is
    /// still empty it is about the same picture as before, for the board covers what the student asked about.
    /// </summary>
    public void Retry() => Post(() => _again?.Invoke());

    /// <summary>Asks for the rest of an answer that stopped halfway.</summary>
    public void Continue() => Post(() =>
    {
        if (_lastQuestion is { } question)
        {
            Begin(question.Text, goesOn: true, question.Wish, Covered, isAgain: true);
        }
    });

    /// <summary>Opens the board without a question.</summary>
    public void OpenBoard() => Post(OpenBoardNow);

    /// <summary>
    /// The list of boards is about to come. An answer on the screen ends first, or it would talk on and draw where nobody
    /// sees it. Ends when that is done.
    /// </summary>
    public Task MakeWayForBoardAsync() => PostAsync(() =>
    {
        if (!_parts.Board.IsOpen)
        {
            EndTurn();
        }
    });

    /// <summary>Asks the last question again, on the board and with the picture of then.</summary>
    public void GoDeeper() => Post(() =>
    {
        if (_lastQuestion is { } question)
        {
            Begin(question.Text, goesOn: false, BoardWish.Button, _asked);
        }
    });

    /// <summary>
    /// Removes all drawings, and stops an answer that is still coming. On the board it starts a new one instead, and the
    /// drawings on the screen stay.
    /// </summary>
    public void Clear() => Post(ClearNow);

    /// <summary>Removes the newest answer, which is the one still coming if there is one. On the board it is the last step.</summary>
    public void Undo() => Post(UndoNow);

    /// <summary>Ends and forgets everything, on the screen and on the board, so that nothing of it is sent again. Ends when that is done.</summary>
    public Task LetGoAsync() => PostAsync(() =>
    {
        EndTurn();
        (_lastQuestion, _again, _heardLast) = (null, null, []);
        Guarded(_parts.Stage.Clear);
        Guarded(_parts.Board.StartNew);
        Guarded(_parts.Board.Close);
    });

    public async ValueTask DisposeAsync()
    {
        _parts.Key.Happened -= OnKey;
        _parts.Key.EscapePressed -= OnEscape;
        _parts.Key.KeepsEscape = null;
        _parts.Board.EndsAnswer = null;
        _parts.Board.Changed -= OnBoard;
        Post(EndTurn);
        _inbox.Writer.TryComplete();
        await _loop;
        try
        {
            await _working.WaitAsync(ClosingLimit, _parts.Time);
        }
        catch (TimeoutException)
        {
            Trace.TraceError("A part did not stop in time while closing.");
        }
    }

    /// <summary>What the last question was about, when an empty board lies over it now.</summary>
    private ScreenPicture? Covered => _parts.Board.IsOpen ? _asked : null;

    private void Post(Action action) => _inbox.Writer.TryWrite(() => Guarded(action));

    /// <summary>Ends when it is done, or at once when the teacher is gone.</summary>
    private Task PostAsync(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _inbox.Writer.TryWrite(() =>
        {
            Guarded(action);
            done.SetResult();
        }) ? done.Task : Task.CompletedTask;
    }

    /// <summary>For things a turn found out: they count only while it is the current one.</summary>
    private void Post(Turn turn, Action action) => Post(() =>
    {
        if (_turn == turn)
        {
            action();
        }
    });

    /// <summary>A fault in another part must not end the loop, or keep the teacher from finishing what it was doing.</summary>
    internal static void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"The teacher met a fault: {e}");
        }
    }

    private void OnKey(TalkKeyEvent what)
    {
        switch (what)
        {
            case TalkKeyEvent.Pressed:
                Post(GetReady);
                break;
            case TalkKeyEvent.Started:
                Post(Listen);
                break;
            case TalkKeyEvent.Released:
                Post(() =>
                {
                    if (_turn is { Sound: { } sound } turn && _view.State == TeacherState.Listening)
                    {
                        Think(turn, () => HearAsync(turn, sound));
                    }
                });
                break;
            case TalkKeyEvent.Cancelled:
                Post(() =>
                {
                    if (_view.State == TeacherState.Listening)
                    {
                        EndTurn();
                    }
                });
                break;
            case TalkKeyEvent.Tapped:
                Post(WantTextBox);
                break;
        }
    }

    /// <param name="isForBoard">
    /// As it was when the key was pressed. By now the window that has the keyboard may have closed with this very key.
    /// </param>
    private void OnEscape(bool isForBoard) => Post(() =>
    {
        if (isForBoard && _parts.Board.Escape())
        {
            // It lies over everything else on the board, so it is what the student means.
            return;
        }

        if (_turn is not null)
        {
            EndTurn();
        }
        else if (isForBoard)
        {
            _parts.Board.Close();
        }
    });

    private void OnBoard() => Post(FollowBoard);

    /// <summary>The board was opened or closed, by whomever.</summary>
    private void FollowBoard()
    {
        // Also when nothing seems to have changed: it can have been open for a moment, and somebody looked just then.
        WatchEscape();
        var isOpen = _parts.Board.IsOpen;
        if (!isOpen && _turn is { IsOnBoard: true })
        {
            EndTurn();
        }

        if (isOpen == _isBoardOpen)
        {
            return;
        }

        _isBoardOpen = isOpen;
        if (isOpen)
        {
            _wereDrawingsHidden = _parts.Stage.Hidden;
            _parts.Stage.Hidden = true;
        }
        else
        {
            _parts.Stage.Hidden = _wereDrawingsHidden;
            Guarded(() => BoardClosed?.Invoke());
        }
    }

    /// <summary>Only while something needs it.</summary>
    private void WatchEscape() => _parts.Key.WatchEscape = _turn is not null || _parts.Board.IsOpen;

    private void GetReady()
    {
        // Whatever is wrong here comes up again, and is said, when the question is asked.
        Guarded(_parts.Screen.Prepare);
        Guarded(() => _parts.Microphone.Prepare(_parts.Settings.Current.MicrophoneId));
        if (!_parts.Settings.Current.Muted)
        {
            Guarded(_parts.Speaker.Prepare);
        }

        StartQuietly(() => _parts.Recognizer.WarmUpAsync(default));
        var isForBoard = _parts.Board.IsOpen;
        StartQuietly(() => _parts.Tutor.PrepareAsync(isForBoard, default));
    }

    private static void StartQuietly(Func<Task> start) => _ = Task.Run(async () =>
    {
        try
        {
            await start();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"Getting ready failed: {e.Message}");
        }
    });

    private void Listen()
    {
        var turn = NewTurn();
        Show(new(TeacherState.Listening));
        turn.Sound = Task.Run(() => OpenMicrophoneAsync(turn));
        _ = turn.Sound.ContinueWith(
            sound => Post(turn, () => End(turn, ProblemFor(sound.Exception!.InnerException!, turn))),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private async Task<IRecording> OpenMicrophoneAsync(Turn turn)
    {
        // On a thread of its own, because a driver may hold up the call itself.
        var opening = Task.Run(() => _parts.Microphone.StartAsync(_parts.Settings.Current.MicrophoneId, turn.Token));
        IRecording recording;
        try
        {
            recording = await opening.WaitAsync(MicrophoneLimit, _parts.Time, turn.Token);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            // It may still open. Then it must not stay on.
            _ = opening.ContinueWith(
                late => TurnOffAsync(late.Result),
                CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            throw e is TimeoutException ? new MicrophoneUnavailableException(MicrophoneProblem.NoneConnected, e) : e;
        }

        recording.Level += loud =>
        {
            if (!turn.IsOver)
            {
                Level?.Invoke(loud);
            }
        };
        turn.WhenOver(() => _ = TurnOffAsync(recording));
        return recording;
    }

    private static async Task TurnOffAsync(IRecording recording)
    {
        try
        {
            await recording.DisposeAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"The microphone could not be turned off: {e}");
        }
    }

    /// <param name="wish">Who wants the answer on the board, if that is known already.</param>
    /// <param name="picture">What to ask about. Null for the screen or the board as it is now.</param>
    /// <param name="isAgain">See <see cref="Turn.IsAgain"/>.</param>
    private void Begin(string question, bool goesOn, BoardWish? wish, ScreenPicture? picture = null, bool isAgain = false)
    {
        var turn = NewTurn();
        turn.IsAgain = isAgain;
        Think(turn, async () =>
        {
            if (AsCommand(question) is { } command)
            {
                Post(turn, command);
                return null;
            }

            Remember(turn, question, goesOn, wish);
            return await AnswerAsync(turn, picture ?? await TakePictureAsync(turn));
        });
    }

    /// <summary>
    /// The student talks to an open board as to the screen, so then the AI sees the board. Only an empty one shows nothing to
    /// ask about: then it is the page that the board was opened from.
    /// </summary>
    private Task<ScreenPicture> TakePictureAsync(Turn turn)
    {
        if (_parts.Board.OpenedFrom is { } page)
        {
            return Task.FromResult(page);
        }

        var monitor = _parts.Board.Monitor;
        turn.SeesBoard = monitor is not null;
        return monitor is not null ? _parts.Screen.TakeAsync(monitor, turn.Token) : _parts.Screen.TakeAsync(turn.Token);
    }

    /// <summary>From here on, Retry asks this again, whatever goes wrong next.</summary>
    private void Remember(Turn turn, string question, bool goesOn, BoardWish? wish)
    {
        (turn.Question, turn.GoesOn) = (question, goesOn);
        turn.Wish = wish ?? (turn.IsOnBoard || DepthWish.IsIn(question) ? BoardWish.Asked : null);
        RememberLast(turn);
    }

    private void RememberLast(Turn turn)
    {
        var (question, goesOn, wish) = (turn.Question!, turn.GoesOn, turn.Wish);
        Post(turn, () =>
        {
            _lastQuestion = (question, goesOn, wish);
            _again = () => Begin(question, goesOn, wish, Covered, isAgain: true);
        });
    }

    private void OpenBoardNow()
    {
        if (_parts.Board.IsOpen)
        {
            _parts.Board.ComeToFront();
            return;
        }

        // It is there in a moment, so nothing says that something goes on.
        EndTurn();
        var turn = NewTurn();
        turn.Wish = BoardWish.Button;
        _again = OpenBoardNow;
        StartQuietly(() => _parts.Tutor.PrepareAsync(true, default));
        Start(turn, async () =>
        {
            try
            {
                turn.Picture = await _parts.Screen.TakeAsync(turn.Token);
            }
            catch (ScreenUnavailableException e)
            {
                // Nobody asks about the screen. Only what was on it cannot be kept then.
                Trace.TraceWarning($"The board opens without a picture of the screen: {e.Message}");
            }

            Open(turn);
            await turn.Opening!;
            return new(TeacherState.Idle);
        });
    }

    private void Think(Turn turn, Func<Task<TeacherView?>> work)
    {
        turn.IsOnBoard = _parts.Board.IsOpen;
        Show(new(TeacherState.Thinking));
        turn.StartThinking(TooSlowAfter);
        Start(turn, work);
        _ = Task.Run(async () =>
        {
            await Task.Delay(StillThinkingAfter, _parts.Time, turn.Token);
            Post(turn, () =>
            {
                if (_view.State == TeacherState.Thinking)
                {
                    Show(new(TeacherState.StillThinking));
                }
            });
        });
    }

    private void Start(Turn turn, Func<Task<TeacherView?>> work) =>
        _working = Task.WhenAll(_working, Task.Run(() => RunAsync(turn, work)));

    /// <summary>Does the work of a turn and shows how it ended.</summary>
    /// <param name="work">Gives what to show at the end, or null when that was taken care of.</param>
    private async Task RunAsync(Turn turn, Func<Task<TeacherView?>> work)
    {
        TeacherView? end;
        try
        {
            end = await work();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            end = ProblemFor(e, turn);
        }

        if (turn.Answer is { } answer)
        {
            Guarded(() => _parts.Stage.End(answer));
        }

        if (end is not null)
        {
            Post(turn, () => End(turn, end));
        }
    }

    private async Task<TeacherView?> HearAsync(Turn turn, Task<IRecording> sound)
    {
        // The picture comes first: it should show what the student saw when letting go.
        var taking = TakePictureAsync(turn);
        _ = taking.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        var samples = await StopAsync(turn, await sound);
        Recorded?.Invoke(TimeSpan.FromSeconds(samples.Length / 16_000.0), samples.Length == 0 ? 0 : samples.Max(Math.Abs));
        var question = (await _parts.Recognizer.TranscribeAsync(samples, turn.Token)).Trim();
        if (question.Length == 0)
        {
            return new(TeacherState.Problem, Problem: TeacherProblem.NothingHeard);
        }

        if (AsCommand(question) is { } command)
        {
            Post(turn, command);
            return null;
        }

        Remember(turn, question, goesOn: false, null);
        return await AnswerAsync(turn, await taking);
    }

    private async Task<float[]> StopAsync(Turn turn, IRecording recording)
    {
        try
        {
            return await Task.Run(recording.StopAsync).WaitAsync(MicrophoneLimit, _parts.Time, turn.Token);
        }
        catch (TimeoutException e)
        {
            throw new MicrophoneUnavailableException(MicrophoneProblem.Unknown, e);
        }
    }

    private async Task<TeacherView?> AnswerAsync(Turn turn, ScreenPicture picture)
    {
        if (turn.Wish is null && _parts.Board.IsOpen)
        {
            // It came although it was called off a moment ago. Now the student sees the board, not the screen.
            (turn.IsOnBoard, turn.Wish) = (true, BoardWish.Asked);
            RememberLast(turn);
            picture = await TakePictureAsync(turn);
        }

        turn.Picture = picture;
        var answer = Guid.NewGuid();
        var drawn = new List<ScriptCommand>();
        if (turn.Wish is null)
        {
            drawn.AddRange(_parts.Stage.Items
                .Where(i => i.IsInSight && i.Command.IsOn(picture.Monitor))
                .Select(i => picture.Map.ToPicture(i.Command)));
            turn.Do(() =>
            {
                _parts.Stage.Begin(answer, picture);
                turn.Answer = answer;
                if (_parts.Stage.Hidden)
                {
                    _parts.Stage.Hidden = false;
                }
            });
        }
        else
        {
            Open(turn);
        }

        if (!_parts.Settings.Current.Muted)
        {
            Guarded(_parts.Speaker.Prepare);
        }

        var arrived = Channel.CreateUnbounded<Arrived>();
        var reading = ReadAsync(turn, drawn, arrived.Writer);
        try
        {
            await PerformAsync(turn, answer, picture, arrived.Reader);
        }
        catch (Exception)
        {
            turn.StopThinking();
            throw;
        }
        finally
        {
            await Ended(reading);
            while (arrived.Reader.TryRead(out var left))
            {
                Discard(left.Sound);
            }

            // Also when the AI failed, the board that the student asked for is to come, and to stay.
            await Ended(turn.Opening ?? Task.CompletedTask);
        }

        await (turn.Opening ?? Task.CompletedTask);
        await reading; // says why the answer broke off, if it did
        var offersBoard = turn is { OffersBoard: true, Wish: null };
        return turn.HasShown || offersBoard ? new(TeacherState.Idle, OffersBoard: offersBoard) : throw new NothingUsableException();

        static Task Ended(Task task) => task.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
    }

    /// <summary>Lets the board come up for this turn, unless it is open. The AI is asked meanwhile.</summary>
    private void Open(Turn turn)
    {
        turn.Do(() => turn.Opening = OpenAsync(turn));

        // At once, for the AI may still think for a while.
        _ = turn.Opening!.ContinueWith(
            opening => Post(turn, () => End(turn, ProblemFor(opening.Exception!.InnerException!, turn))),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private async Task OpenAsync(Turn turn)
    {
        var board = _parts.Board;
        if (!board.IsOpen)
        {
            var from = _parts.Time.GetTimestamp();
            using var limit = new CancellationTokenSource(OpeningLimit, _parts.Time);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(turn.OverToken, limit.Token);
            try
            {
                await board.OpenAsync(turn.Picture?.Monitor ?? _parts.Screen.PointedAt(), turn.Picture, either.Token);
            }
            catch (Exception e) when (!turn.IsOver && e is not OutOfMemoryException)
            {
                Trace.TraceError($"The blackboard did not open: {e}");
                throw new BoardUnavailableException(e);
            }

            // Before the look, or closing it in between would be noticed by nobody.
            turn.IsOnBoard = true;
            if (!board.IsOpen)
            {
                // The student closed it again, and with it the answer.
                Post(turn, EndTurn);
                throw new OperationCanceledException("The board was closed.");
            }

            Guarded(() => BoardOpened?.Invoke(turn.Wish!.Value, _parts.Time.GetElapsedTime(from)));
        }
        else
        {
            turn.FoundBoardOpen = true;
        }
    }

    /// <summary>Takes in the answer as fast as it comes, and prepares each sentence before it is needed.</summary>
    private async Task ReadAsync(Turn turn, IReadOnlyList<ScriptCommand> drawn, ChannelWriter<Arrived> arrived)
    {
        var mine = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = Interlocked.Exchange(ref _asking, mine.Task);
        try
        {
            await before.WaitAsync(turn.Token);
            var question = new TutorQuestion(turn.Question!, turn.GoesOn, turn.Picture!, drawn, turn.HeardBefore);
            if (turn.Wish is null)
            {
                await AskAsync(turn, question, arrived);
            }

            if (turn.Wish is not null)
            {
                // In this order, for the question itself is not something said before.
                var sight = _parts.Board.Sight;
                if (!turn.IsAgain || sight.Talk.LastOrDefault(t => t.IsStudent)?.Text != turn.Question)
                {
                    turn.Do(() => _parts.Board.AddTalk(new(IsStudent: true, turn.Question!)));
                }

                await AskAsync(turn, question with { AlreadyDrawn = [], Board = sight }, arrived);
            }
        }
        finally
        {
            arrived.TryComplete();
            _ = before.ContinueWith(_ => mine.SetResult(), TaskScheduler.Default);
        }
    }

    /// <summary>
    /// Asks one of the two AIs. When the one for the screen wants the board, the rest of what it says is left out, and
    /// <see cref="Turn.Wish"/> is set.
    /// </summary>
    private async Task AskAsync(Turn turn, TutorQuestion question, ChannelWriter<Arrived> arrived)
    {
        var isForBoard = question.Board is not null;
        var isHandedOver = false;
        using var enough = new CancellationTokenSource(Timeout.InfiniteTimeSpan, _parts.Time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(turn.Token, enough.Token);
        turn.Do(() => turn.WasAsked = true);
        turn.StartThinking(TooSlowAfter);
        try
        {
            await foreach (var command in _parts.Tutor.AskAsync(question, either.Token))
            {
                turn.StartThinking(TooSlowAfter);
                if (command is OpenBoard && !isForBoard && !isHandedOver)
                {
                    isHandedOver = true;
                    turn.Wish = BoardWish.ByAi;
                    RememberLast(turn);
                    Open(turn);
                    enough.CancelAfter(HandoverLimit);
                }
                else if (!isHandedOver)
                {
                    arrived.TryWrite(new(command, command is Say say ? PrepareAsync(say.Text, turn.Token) : null, isForBoard));
                }
            }
        }
        catch (Exception e) when (isHandedOver && !turn.Token.IsCancellationRequested && e is not OutOfMemoryException)
        {
            Trace.TraceInformation($"The AI for the screen was not heard to its end: {e.Message}");
        }
    }

    /// <summary>Null when the sentence can only be shown.</summary>
    private async Task<ISpokenSentence?> PrepareAsync(string text, CancellationToken ct)
    {
        var settings = _parts.Settings.Current;
        if (settings.Muted || !_parts.Speaker.CanSpeak(text))
        {
            return null;
        }

        try
        {
            return await _parts.Speaker.PrepareAsync(text, settings.Speaking, ct);
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            Trace.TraceWarning($"A sentence could not be spoken: {e.Message}");
            return null;
        }
    }

    /// <summary>Speaks and draws: drawings belong to the sentence before them, and the next sentence waits for both.</summary>
    private async Task PerformAsync(Turn turn, Guid answer, ScreenPicture picture, ChannelReader<Arrived> arrived)
    {
        var sentence = Task.CompletedTask;
        try
        {
            await foreach (var (command, sound, isForBoard) in arrived.ReadAllAsync(turn.OverToken))
            {
                if (command is Say say)
                {
                    try
                    {
                        await sentence;
                    }
                    catch
                    {
                        Discard(sound);
                        throw;
                    }

                    var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    sentence = SayAsync(turn, say.Text, sound!, isForBoard, begun);
                    await Task.WhenAny(begun.Task, sentence);
                }
                else if (isForBoard && command is Prefer wish)
                {
                    // Stopped while the block before it was written, the answer can still come as far as this.
                    turn.OverToken.ThrowIfCancellationRequested();
                    Remember(turn, wish.Text);
                }
                else if (isForBoard)
                {
                    await WriteAsync(turn, answer, command);
                }
                else if (command is OfferBoard)
                {
                    turn.OffersBoard = true;
                }
                else if (command.Area() is not null && picture.Map.ToScreen(command) is { } placed)
                {
                    placed = await SnapAsync(turn, answer, placed);
                    await MakeAsync(turn, () => _parts.Stage.DrawAsync(answer, placed, turn.OverToken));
                }
            }
        }
        finally
        {
            await sentence;
        }
    }

    private async Task WriteAsync(Turn turn, Guid answer, ScriptCommand command)
    {
        if (command is not Change && !Blackboard.IsBlock(command))
        {
            Trace.TraceInformation($"Left out on the blackboard: {command.GetType().Name}");
            return;
        }

        await turn.Opening!.WaitAsync(turn.OverToken);
        if (command is Change change && _parts.Board.Sight.Blocks.All(b => b.Id != change.Block))
        {
            // It may have been taken away meanwhile. Nothing else is changed in its place.
            Trace.TraceWarning("Left out on the blackboard: a change of a block that is not there");
            return;
        }

        await MakeAsync(turn, () =>
        {
            if (turn.FoundBoardOpen && !turn.HasWritten)
            {
                // They may have asked about another window, which is in the picture by now. An answer that nobody sees helps
                // nobody. Only once: whoever goes away after that wants to be there.
                _parts.Board.ComeToFront();
            }

            turn.HasWritten = true;
            return _parts.Board.WriteAsync(answer, command, turn.OverToken);
        });
    }

    /// <summary>
    /// How the student wants every answer. The conversation goes on as it is: the tutor tells the AI with the next question.
    /// </summary>
    private void Remember(Turn turn, string wish)
    {
        string? problem = null;
        try
        {
            _parts.Settings.Change(s => s with { Preferences = [.. s.Preferences, wish] });
        }
        catch (IOException e)
        {
            Trace.TraceWarning($"How the student wants every answer could not be saved: {e.Message}");
            problem = e.Message;
        }

        // Also without a word, the student hears of it.
        turn.HasShown = true;
        Guarded(() => Remembered?.Invoke(problem));
    }

    /// <summary>A drawing or a block that fails is left out. The rest of the answer is still worth having.</summary>
    private async Task MakeAsync(Turn turn, Func<Task> start)
    {
        try
        {
            Task? making = null;
            turn.Do(() => making = start());
            MarkShown(turn);
            await making!;
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            Trace.TraceError($"A drawing failed: {e}");
        }
    }

    /// <summary>For a sentence that was prepared, but will not be played.</summary>
    private static void Discard(Task<ISpokenSentence?>? sound) => _ = sound?.ContinueWith(
        s => s.Result?.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

    private async Task SayAsync(Turn turn, string text, Task<ISpokenSentence?> sound, bool isForBoard, TaskCompletionSource begun)
    {
        // The student may have changed the sound since the sentence was prepared.
        using var spoken = await sound ?? await PrepareAsync(text, turn.OverToken);
        if (spoken is not null && !_parts.Settings.Current.Muted)
        {
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(turn.OverToken);
            void BeQuiet(SarvSettings settings)
            {
                if (settings.Muted)
                {
                    Guarded(quiet.Cancel);
                }
            }

            _parts.Settings.Changed += BeQuiet;
            try
            {
                Task? playing = null;
                turn.Do(() => playing = spoken.PlayAsync(() => Begun(isSpoken: true, spoken.Length), quiet.Token));
                await playing!;
                return;
            }
            catch (OperationCanceledException) when (!turn.IsOver)
            {
                // Muted in the middle: the sentence is shown instead.
            }
            catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
            {
                Trace.TraceWarning($"A sentence could not be played: {e.Message}");
            }
            finally
            {
                _parts.Settings.Changed -= BeQuiet;
            }
        }

        var length = ReadingTime(text);
        Begun(isSpoken: false, length);
        await Task.Delay(length, _parts.Time, turn.OverToken);

        void Begun(bool isSpoken, TimeSpan takes)
        {
            if (turn.Hear(new(text, isSpoken, takes)) && isForBoard)
            {
                turn.TryDo(() => _parts.Board.AddTalk(new(IsStudent: false, text)));
            }

            MarkShown(turn);
            begun.TrySetResult();
        }
    }

    private static TimeSpan ReadingTime(string text) => TimeSpan.FromMilliseconds(Math.Max(1500, 65 * text.Length));

    private void MarkShown(Turn turn)
    {
        turn.HasShown = true;
        var caption = turn.Caption;
        Post(turn, () => Show(new(TeacherState.Answering, caption)));
    }

    /// <summary>
    /// Moves a shape to the exact edges of the thing it names, if Windows knows it. Windows says where the thing is
    /// now, so this is right only while the page stands as it stood in the picture.
    /// </summary>
    private async Task<ScriptCommand> SnapAsync(Turn turn, Guid answer, ScriptCommand shape)
    {
        const double near = 40;
        var name = shape switch { Circle c => c.Target, Box b => b.Target, Underline u => u.Target, _ => null };
        if (name is null || shape.Area() is not { } area)
        {
            return shape;
        }

        RectD? found;
        try
        {
            found = await _parts.Elements.FindAsync(name, area, turn.OverToken);
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            Trace.TraceWarning($"Looking for a thing on the screen failed: {e.Message}");
            return shape;
        }

        if (found is not { Width: > 0, Height: > 0 } edges || Distance(area, edges) > near || !_parts.Stage.IsUnmoved(answer, edges))
        {
            return shape;
        }

        return shape switch
        {
            Box b => b with { Rect = edges },
            Underline u => u with { From = new(edges.X, edges.Bottom), To = new(edges.Right, edges.Bottom) },
            // Round the thing rather than through its corners.
            Circle c => c with
            {
                Center = new(edges.X + (edges.Width / 2), edges.Y + (edges.Height / 2)),
                Rx = (edges.Width / 2 * 1.1) + 6,
                Ry = (edges.Height / 2 * 1.1) + 6,
            },
            _ => shape,
        };
    }

    private static double Distance(RectD a, RectD b)
    {
        var across = Math.Max(0, Math.Max(a.X - b.Right, b.X - a.Right));
        var down = Math.Max(0, Math.Max(a.Y - b.Bottom, b.Y - a.Bottom));
        return Math.Sqrt((across * across) + (down * down));
    }

    /// <summary>What to do when the student asked for no answer, but for the drawings to go.</summary>
    private Action? AsCommand(string question) => SpokenCommand.In(question) switch
    {
        SpokenCommand.Kind.Clear => ClearNow,
        SpokenCommand.Kind.Undo => UndoNow,
        _ => null,
    };

    private void ClearNow()
    {
        var isOnBoard = _parts.Board.IsOpen || _turn is { Wish: not null };
        EndTurn();
        if (isOnBoard)
        {
            _parts.Board.StartNew();
        }
        else
        {
            _parts.Stage.Clear();
        }
    }

    private void UndoNow()
    {
        // In this order: once the turn is over, no answer can begin any more.
        var turn = _turn;
        var isOnBoard = _parts.Board.IsOpen || turn is { Wish: not null };
        EndTurn();
        if (isOnBoard)
        {
            // An answer that has written nothing yet is taken back by stopping it.
            if (turn is not { Question: not null, HasWritten: false })
            {
                _parts.Board.Undo();
            }
        }
        else if (turn?.Answer is { } answer)
        {
            _parts.Stage.Remove(answer);
        }
        else
        {
            _parts.Stage.UndoLast();
        }
    }

    private Turn NewTurn()
    {
        Retire();
        _turn = new Turn(_parts.Time) { HeardBefore = _heardLast };
        WatchEscape();
        return _turn;
    }

    /// <summary>Ends the current turn, if there is one.</summary>
    private void Retire()
    {
        if (_turn is not { } turn)
        {
            return;
        }

        turn.Finish();
        _turn = null;
        WatchEscape();

        // A question that the tutor never got is no answer. And when the rest of an answer was asked for but nothing
        // of it was heard, the place to go on from is still the old one.
        if (turn.WasAsked && !(turn.GoesOn && turn.Heard.Count == 0))
        {
            _heardLast = turn.Heard;
        }
    }

    private void EndTurn()
    {
        Retire();
        Show(new(TeacherState.Idle));
    }

    private void End(Turn turn, TeacherView view)
    {
        Retire();
        var isCovered = view.CanRetry && turn is { Question: not null, Wish: not null, HasWritten: false, SeesBoard: false };
        _asked = view.OffersBoard || isCovered ? turn.Picture : null;
        Show(view);
        if (turn.Sound is { IsFaulted: true })
        {
            WantTextBox();
        }
    }

    private void WantTextBox() => Guarded(() => TextBoxWanted?.Invoke());

    private void Show(TeacherView view)
    {
        if (view == _view)
        {
            return;
        }

        _view = view;
        if (!view.OffersBoard && !view.CanRetry)
        {
            _asked = null;
        }

        Guarded(() => Changed?.Invoke(view));
    }

    private static TeacherView ProblemFor(Exception fault, Turn turn)
    {
        var (problem, detail) = fault switch
        {
            OperationCanceledException => (turn.HasShown ? TeacherProblem.CutShort : TeacherProblem.TooSlow, null),
            AiException { Failure: AiFailure.UsageLimit } e => (TeacherProblem.UsageLimit, e.Message),
            AiException e when turn.HasShown => (TeacherProblem.CutShort, e.Message),
            AiException e => (e.Failure switch
            {
                AiFailure.NotInstalled => TeacherProblem.AiNotConnected,
                AiFailure.SignedOut => TeacherProblem.AiSignedOut,
                AiFailure.Offline => TeacherProblem.Offline,
                AiFailure.Refused => TeacherProblem.Refused,
                AiFailure.Stopped => TeacherProblem.CutShort,
                _ => TeacherProblem.Unknown,
            }, e.Message),
            NothingUsableException => (TeacherProblem.NothingUsable, null),
            SpeechModelMissingException => (TeacherProblem.SpeechModelMissing, null),
            BoardUnavailableException e => (TeacherProblem.BoardUnavailable, e.Message),
            ScreenUnavailableException e => (TeacherProblem.ScreenUnavailable, e.Message),
            MicrophoneUnavailableException e => (e.Problem switch
            {
                MicrophoneProblem.BlockedByWindows => TeacherProblem.MicrophoneBlocked,
                MicrophoneProblem.NoneConnected => TeacherProblem.NoMicrophone,
                MicrophoneProblem.InUse => TeacherProblem.MicrophoneInUse,
                _ => TeacherProblem.Unknown,
            }, e.Message),
            _ => (TeacherProblem.Unknown, (string?)fault.Message),
        };
        return new(
            TeacherState.Problem, Problem: problem, Detail: detail,
            CanRetry: turn.Question is not null || turn.Wish is not null, CanContinue: problem == TeacherProblem.CutShort && turn.HasShown);
    }

    /// <param name="Sound">For a sentence.</param>
    private readonly record struct Arrived(ScriptCommand Command, Task<ISpokenSentence?>? Sound, bool IsForBoard);

    private sealed class NothingUsableException : Exception;

    private sealed class BoardUnavailableException(Exception inner) : Exception(inner.Message, inner);
}
