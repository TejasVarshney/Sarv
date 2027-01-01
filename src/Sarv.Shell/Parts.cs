using System.Diagnostics;
using Sarv.AI.Api;
using Sarv.AI.ClaudeCode;
using Sarv.AI.Codex;
using Sarv.AI.Tutoring;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Core.Speaking;
using Sarv.Core.Teaching;
using Sarv.Overlay;
using Sarv.Shell.Logic;
using Sarv.Windows;
using Sarv.Windows.Keys;
using Sarv.Windows.Seeing;
using Sarv.Windows.Sound;

namespace Sarv.Shell;

/// <summary>Everything the app is made of. It belongs to whoever made it. This is the only place where the parts are made and closed.</summary>
internal sealed record Parts(
    ITalkKey Key, IMicrophone Microphone, ISpeechRecognizer Recognizer, IScreenReader Screen, IElementFinder Elements, ISpeaker Speaker,
    IDrawingStage Stage, IBoardStage Board, ITutor Tutor, ISettingsStore Settings, ISecretStore Secrets, IAiChecks Checks, SpeechFiles Speech) : IAsyncDisposable
{
    /// <summary>The stage and the screen reader look at it until they are closed.</summary>
    public IWindowTracker? Windows { get; init; }

    /// <summary>Ends the conversation with the AI, which forgets everything.</summary>
    public Func<CancellationToken, Task> Forget { get; init; } = _ => Task.CompletedTask;

    /// <summary>Does ahead of time what makes the blackboard slow to open the first time.</summary>
    public Func<Task> GetBoardReady { get; init; } = () => Task.CompletedTask;

    /// <summary>Opens the blackboard with the list of boards on it.</summary>
    public Func<MonitorInfo, CancellationToken, Task> ShowBoards { get; init; } = (_, _) => Task.CompletedTask;

    /// <summary>Writes at once what of the boards is not on the disk yet. With true, Sarv quits and has little time.</summary>
    public Func<bool, Task> KeepBoards { get; init; } = _ => Task.CompletedTask;

    /// <summary>Runs what deletes the boards, and from then on nothing is written of those of until now.</summary>
    public Func<Action, Task> ForgetBoards { get; init; } = delete =>
    {
        delete();
        return Task.CompletedTask;
    };

    /// <summary>
    /// The parts that students get. The key is paused at first, so that nothing starts before the island is there. No agent
    /// is started and no speech model loaded before the first question.
    /// </summary>
    /// <param name="board">It has a window, which only the app itself can make.</param>
    /// <param name="key">In place of the keyboard, for measuring.</param>
    /// <param name="microphone">In place of the real one, for measuring.</param>
    /// <param name="open">Opens the pictures of a monitor, for counting how often that happens.</param>
    public static Parts Real(
        SarvFolders folders, ISettingsStore settings, IBoardStage board, ITalkKey? key = null, IMicrophone? microphone = null, Func<MonitorInfo, IFrameSource>? open = null)
    {
        var time = TimeProvider.System;
        open ??= m => new GraphicsCaptureFrameSource(m);
        var speech = new SpeechFiles(folders.Models, Environment.GetEnvironmentVariable("SARV_MODELS"));
        var secrets = new CredentialStore(folders.SecretPrefix);
        var windows = new WindowTracker();
        var stage = new DrawingStage(windows, open, settings, time);
        var tutor = new Tutor([new ClaudeCodeConnection(folders.Private), new CodexConnection(folders.Private), new ApiConnection(secrets, settings)], settings);
        return new(
            key ?? new TalkKey { Paused = true }, microphone ?? new Microphone(), new SpeechModelHost(speech.Find, settings, time),
            new ScreenReader(() => stage.InSight, open, windows, time), new ElementFinder(windows), new Speaker(speech.FindVoices),
            stage, board, tutor, settings, secrets, tutor, speech)
        {
            Windows = windows, Forget = tutor.ForgetAsync,
        };
    }

    /// <param name="gate">What stands before the tutor.</param>
    public Teacher MakeTeacher(TutorGate gate) =>
        new(new(Key, Microphone, Recognizer, Screen, Elements, Speaker, Stage, Board, gate, Settings, TimeProvider.System));

    /// <summary>Close the teacher first. A part that cannot be closed must not keep an agent running.</summary>
    public async ValueTask DisposeAsync()
    {
        var agent = CloseAsync(() => Tutor.DisposeAsync().AsTask());
        var speech = CloseAsync(async () =>
        {
            await Speech.StopAsync();
            await Recognizer.DisposeAsync();
        });
        await CloseAsync(() => Task.Run(Key.Dispose));
        await CloseAsync(() => Task.Run(Speaker.Dispose));
        await CloseAsync(() => Task.Run(Stage.Dispose));
        await CloseAsync(() => Task.Run(Board.Dispose));
        await CloseAsync(() => Task.Run(Screen.Dispose));
        await CloseAsync(() => Task.Run(() => Windows?.Dispose()));
        await Task.WhenAll(agent, speech);
    }

    private static async Task CloseAsync(Func<Task> close)
    {
        try
        {
            await close();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"A part could not be closed: {e}");
        }
    }
}
