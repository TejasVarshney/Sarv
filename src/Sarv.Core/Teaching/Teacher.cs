using System.Diagnostics;
using System.Threading.Channels;
using Sarv.Core.Ai;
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
    ISpeaker Speaker, IDrawingStage Stage, ITutor Tutor, ISettingsStore Settings, TimeProvider Time);

/// <summary>
/// Leads a question from the key press to the finished answer. Any thread may use it. What happens is handled one
/// thing after another on a loop of its own, so keys, buttons and answers never cross. At most one <see cref="Turn"/>
/// is current; whatever an older one still does is without effect.
/// </summary>
public sealed class Teacher : IAsyncDisposable
{
    private const string GoOn = "Please go on from where you stopped.";

    private static readonly TimeSpan StillThinkingAfter = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TooSlowAfter = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan MicrophoneOpensWithin = TimeSpan.FromSeconds(3);

    private readonly TeacherParts _parts;
    private readonly Channel<Action> _inbox = Channel.CreateUnbounded<Action>(new() { SingleReader = true });
    private readonly Task _loop;
    private Turn? _turn;
    private string? _lastQuestion;
    private volatile TeacherView _view = new(TeacherState.Idle);

    // The tutor takes one question at a time, and needs a moment to stop an answer.
    private Task _asking = Task.CompletedTask;

    // Everything still under way, also of turns that are over. Changed only on the loop.
    private Task _working = Task.CompletedTask;

    public Teacher(TeacherParts parts)
    {
        _parts = parts;
        parts.Key.Happened += OnKey;
        parts.Key.EscapePressed += Stop;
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

    /// <summary>How loud the student is, from 0 to 1, while listening.</summary>
    public event Action<float>? Level;

    /// <summary>The student wants to type, or has to, because the microphone cannot be used.</summary>
    public event Action? TextBoxWanted;

    public void Ask(string typed)
    {
        if (!string.IsNullOrWhiteSpace(typed))
        {
            Post(() => Begin(typed.Trim()));
        }
    }

    /// <summary>Stops listening, thinking or answering. What is drawn stays.</summary>
    public void Stop() => Post(EndTurn);

    /// <summary>Asks the last question again, about the screen as it is now.</summary>
    public void Retry() => Post(() =>
    {
        if (_lastQuestion is { } question)
        {
            Begin(question);
        }
    });

    public void Continue() => Post(() => Begin(GoOn));

    /// <summary>Removes all drawings, and stops an answer that is still coming.</summary>
    public void Clear() => Post(ClearNow);

    /// <summary>Removes the newest answer, which is the one still coming if there is one.</summary>
    public void Undo() => Post(UndoNow);

    public async ValueTask DisposeAsync()
    {
        _parts.Key.Happened -= OnKey;
        _parts.Key.EscapePressed -= Stop;
        Post(EndTurn);
        _inbox.Writer.TryComplete();
        await _loop;
        await _working;
    }

    private void Post(Action action) => _inbox.Writer.TryWrite(() => Guarded(action));

    /// <summary>For things a turn found out: they count only while it is the current one.</summary>
    private void Post(Turn turn, Action action) => Post(() =>
    {
        if (_turn == turn)
        {
            action();
        }
    });

    /// <summary>A fault in someone's event handler must not end the loop.</summary>
    private static void Guarded(Action action)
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
                Post(() => TextBoxWanted?.Invoke());
                break;
        }
    }

    private void GetReady()
    {
        // Whatever is wrong here comes up again, and is said, when the question is asked.
        _parts.Screen.Prepare();
        Forget(() => _parts.Recognizer.WarmUpAsync(default));
        Forget(() => _parts.Tutor.PrepareAsync(default));

        static void Forget(Func<Task> start) => _ = Task.Run(async () =>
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
    }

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
        var opening = _parts.Microphone.StartAsync(_parts.Settings.Current.MicrophoneId, turn.Token);
        IRecording recording;
        try
        {
            recording = await opening.WaitAsync(MicrophoneOpensWithin, _parts.Time, turn.Token);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            // It may still open. Then it must not stay on.
            _ = opening.ContinueWith(
                late => late.Result.DisposeAsync().AsTask(),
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
        turn.WhenOver(() => _ = recording.DisposeAsync().AsTask());
        return recording;
    }

    private void Begin(string question)
    {
        var turn = NewTurn();
        Think(turn, async () =>
        {
            if (AsCommand(question) is { } command)
            {
                Post(turn, command);
                return null;
            }

            return await AnswerAsync(turn, question, await _parts.Screen.TakeAsync(turn.Token));
        });
    }

    private void Think(Turn turn, Func<Task<TeacherView?>> work)
    {
        Show(new(TeacherState.Thinking));
        turn.StartThinking(TooSlowAfter);
        _working = Task.WhenAll(_working, Task.Run(() => RunAsync(turn, work)));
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
            _parts.Stage.End(answer);
        }

        if (end is not null)
        {
            Post(turn, () => End(turn, end));
        }
    }

    private async Task<TeacherView?> HearAsync(Turn turn, Task<IRecording> sound)
    {
        // The picture comes first: it should show what the student saw when letting go.
        var taking = _parts.Screen.TakeAsync(turn.Token);
        _ = taking.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        var samples = await (await sound).StopAsync();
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

        turn.Question = question;
        return await AnswerAsync(turn, question, await taking);
    }

    private async Task<TeacherView?> AnswerAsync(Turn turn, string question, ScreenPicture picture)
    {
        turn.Question = question;
        Post(turn, () => _lastQuestion = question);
        var drawn = _parts.Stage.Items
            .Where(i => i.IsInSight && i.Command.IsOn(picture.Monitor))
            .Select(i => picture.Map.ToPicture(i.Command))
            .ToList();
        var answer = Guid.NewGuid();
        turn.Do(() =>
        {
            _parts.Stage.Begin(answer, picture);
            turn.Answer = answer;
            if (_parts.Stage.Hidden)
            {
                _parts.Stage.Hidden = false;
            }
        });

        var arrived = Channel.CreateUnbounded<(ScriptCommand Command, Task<ISpokenSentence?>? Sound)>();
        var reading = ReadAsync(turn, new(question, picture, drawn), arrived.Writer);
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
            await reading.ContinueWith(_ => { }, TaskScheduler.Default);
            while (arrived.Reader.TryRead(out var left))
            {
                _ = left.Sound?.ContinueWith(
                    s => s.Result?.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            }
        }

        await reading; // says why the answer broke off, if it did
        return turn.HasShown ? new(TeacherState.Idle) : throw new NothingUsableException();
    }

    /// <summary>Takes in the answer as fast as it comes, and prepares each sentence before it is needed.</summary>
    private async Task ReadAsync(
        Turn turn, TutorQuestion question, ChannelWriter<(ScriptCommand Command, Task<ISpokenSentence?>? Sound)> arrived)
    {
        var mine = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = Interlocked.Exchange(ref _asking, mine.Task);
        try
        {
            await before.WaitAsync(turn.Token);
            await foreach (var command in _parts.Tutor.AskAsync(question, turn.Token))
            {
                turn.StartThinking(TooSlowAfter);
                arrived.TryWrite((command, command is Say say ? PrepareAsync(say.Text, turn.Token) : null));
            }
        }
        finally
        {
            arrived.TryComplete();
            _ = before.ContinueWith(_ => mine.SetResult(), TaskScheduler.Default);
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
    private async Task PerformAsync(
        Turn turn, Guid answer, ScreenPicture picture, ChannelReader<(ScriptCommand Command, Task<ISpokenSentence?>? Sound)> arrived)
    {
        var sentence = Task.CompletedTask;
        try
        {
            await foreach (var (command, sound) in arrived.ReadAllAsync(turn.OverToken))
            {
                if (command is Say say)
                {
                    await sentence;
                    var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    sentence = SayAsync(turn, say.Text, sound!, begun);
                    await Task.WhenAny(begun.Task, sentence);
                }
                else if (command.Area() is not null && picture.Map.ToScreen(command) is { } placed)
                {
                    placed = await SnapAsync(turn, answer, placed);
                    Task? drawing = null;
                    turn.Do(() => drawing = _parts.Stage.DrawAsync(answer, placed, turn.OverToken));
                    MarkShown(turn);
                    await drawing!;
                }
            }
        }
        finally
        {
            await sentence;
        }
    }

    private async Task SayAsync(Turn turn, string text, Task<ISpokenSentence?> sound, TaskCompletionSource begun)
    {
        using var spoken = await sound;
        if (spoken is not null)
        {
            Task? playing = null;
            turn.Do(() => playing = spoken.PlayAsync(Begun, turn.OverToken));
            try
            {
                await playing!;
                return;
            }
            catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
            {
                Trace.TraceWarning($"A sentence could not be played: {e.Message}");
            }
        }

        Begun();
        await Task.Delay(ReadingTime(text), _parts.Time, turn.OverToken);

        void Begun()
        {
            turn.Caption = text;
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
        EndTurn();
        _parts.Stage.Clear();
    }

    private void UndoNow()
    {
        // In this order: once the turn is over, no answer can begin any more.
        var turn = _turn;
        EndTurn();
        if (turn?.Answer is { } answer)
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
        _turn?.Finish();
        return _turn = new Turn(_parts.Time);
    }

    private void EndTurn()
    {
        _turn?.Finish();
        _turn = null;
        Show(new(TeacherState.Idle));
    }

    private void End(Turn turn, TeacherView view)
    {
        turn.Finish();
        _turn = null;
        Show(view);
        if (turn.Sound is { IsFaulted: true })
        {
            TextBoxWanted?.Invoke();
        }
    }

    private void Show(TeacherView view)
    {
        if (view == _view)
        {
            return;
        }

        _view = view;
        _parts.Key.WatchEscape = view.State is TeacherState.Listening or TeacherState.Thinking or TeacherState.StillThinking or TeacherState.Answering;
        Changed?.Invoke(view);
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
            ScreenUnavailableException e => (TeacherProblem.ScreenUnavailable, e.Message),
            MicrophoneUnavailableException e => (e.Problem switch
            {
                MicrophoneProblem.BlockedByWindows => TeacherProblem.MicrophoneBlocked,
                MicrophoneProblem.NoneConnected => TeacherProblem.NoMicrophone,
                _ => TeacherProblem.Unknown,
            }, e.Message),
            _ => (TeacherProblem.Unknown, (string?)fault.Message),
        };
        return new(
            TeacherState.Problem, Problem: problem, Detail: detail,
            CanRetry: turn.Question is not null, CanContinue: problem == TeacherProblem.CutShort && turn.HasShown);
    }

    private sealed class NothingUsableException : Exception;
}
