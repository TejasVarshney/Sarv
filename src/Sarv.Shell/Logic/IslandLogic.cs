using Sarv.Core.Settings;
using Sarv.Core.Teaching;

namespace Sarv.Shell.Logic;

/// <summary>Decides what the island shows. How it looks is decided in the Island folder.</summary>
internal static class IslandLogic
{
    private static readonly TimeSpan MessageStays = TimeSpan.FromSeconds(8);

    /// <param name="typing">The student clicked the island to type.</param>
    /// <param name="notice">Shown also under the pointer, which is still there after a click on Save.</param>
    /// <param name="onBoard">The blackboard is open, and <paramref name="hasDrawings"/> is about what is written there.</param>
    public static IslandView Show(TeacherView teacher, bool hasDrawings, bool hidden, bool open, bool fullScreen, SarvSettings settings, bool typing = false,
        IslandNotice? notice = null, bool onBoard = false)
    {
        IslandAction[] drawings = (hasDrawings, onBoard) switch
        {
            (false, _) => [],
            (true, true) => [IslandAction.Clear, IslandAction.Undo],
            _ => [IslandAction.Clear, IslandAction.Undo, hidden ? IslandAction.Show : IslandAction.Hide, IslandAction.Save],
        };
        IslandAction[] now = teacher.OffersBoard ? [.. drawings, IslandAction.GoDeeper] : drawings;
        return teacher.State switch
        {
            TeacherState.Listening => View(IslandKind.Listening, Text.Listening),
            TeacherState.Thinking => View(IslandKind.Thinking, Text.Thinking, IslandAction.Stop),
            TeacherState.StillThinking => View(IslandKind.Thinking, Text.StillThinking, IslandAction.Stop),
            TeacherState.Answering => Answer(teacher.Caption, settings.Captions),
            TeacherState.Problem => Problem(teacher, typing),
            _ when notice is not null && !typing => View(IslandKind.Notice, null, notice.CanShowFile ? [IslandAction.ShowInFolder] : []) with
            {
                Text = notice.Text, GoesAwayAfter = MessageStays,
            },
            _ when open => View(IslandKind.Open, null, [.. now, .. onBoard ? (IslandAction[])[] : [IslandAction.Board, IslandAction.Boards], IslandAction.Settings]) with { HasTextBox = true },
            _ when fullScreen => View(IslandKind.Line, null),
            _ when hasDrawings => View(IslandKind.Drawings, null, now),

            // Without a way to send it away it would stand there until the next question.
            _ when teacher.OffersBoard => View(IslandKind.Drawings, null, IslandAction.GoDeeper, IslandAction.Dismiss),
            _ => View(IslandKind.Dot, null),
        };
    }

    private static IslandView Answer(Caption? caption, bool wantsCaptions) => caption switch
    {
        null => View(IslandKind.Thinking, Text.Drawing, IslandAction.Stop, IslandAction.Clear),
        { IsSpoken: true } when !wantsCaptions => View(IslandKind.Speaking, null, IslandAction.Stop, IslandAction.Clear),
        _ => View(IslandKind.Caption, null, IslandAction.Stop, IslandAction.Clear) with { Caption = caption },
    };

    private static IslandView Problem(TeacherView teacher, bool typing)
    {
        var problem = teacher.Problem ?? TeacherProblem.Unknown;
        IslandAction[] retry = teacher.CanRetry ? [IslandAction.Retry] : [];
        var (text, buttons) = problem switch
        {
            TeacherProblem.NothingHeard => (Text.NothingHeard, []),
            TeacherProblem.NoMicrophone => (Text.NoMicrophone, []),
            TeacherProblem.MicrophoneInUse => (Text.MicrophoneInUse, []),
            TeacherProblem.MicrophoneBlocked => (Text.MicrophoneBlocked, [IslandAction.AllowMicrophone]),
            TeacherProblem.SpeechModelMissing => (Text.SpeechModelMissing, [IslandAction.SetUpSpeech]),
            TeacherProblem.ScreenUnavailable => (Text.ScreenUnavailable, retry),
            TeacherProblem.AiNotConnected or TeacherProblem.AiSignedOut => (Text.NotConnected, [IslandAction.Connect]),
            TeacherProblem.Offline => (Text.Offline, retry),
            TeacherProblem.UsageLimit => (Text.UsageLimit, [IslandAction.SwitchAi]),
            TeacherProblem.Refused => (Text.Refused, []),
            TeacherProblem.CutShort => (Text.CutShort, teacher.CanContinue ? [IslandAction.Continue] : retry),
            TeacherProblem.NothingUsable => (Text.NothingUsable, retry),
            TeacherProblem.TooSlow => (Text.TooSlow, retry),
            TeacherProblem.BoardUnavailable => (Text.BoardUnavailable, retry),
            _ => (Text.Unknown, retry),
        };

        var detail = string.IsNullOrWhiteSpace(teacher.Detail) ? null : teacher.Detail.Trim();
        var hasMore = text == Text.Unknown && detail is not null;
        if (hasMore)
        {
            buttons = [.. buttons, IslandAction.More];
        }

        // Without a button it goes by itself; with one it waits for the student, who can also send it away.
        var stays = buttons.Length > 0;
        var view = View(IslandKind.Problem, text, stays ? [.. buttons, IslandAction.Dismiss] : buttons);
        return view with
        {
            Text = problem == TeacherProblem.UsageLimit && detail is not null ? detail : view.Text,
            Detail = hasMore ? detail : null,
            HasTextBox = typing || problem is TeacherProblem.NoMicrophone or TeacherProblem.MicrophoneInUse or TeacherProblem.MicrophoneBlocked,
            GoesAwayAfter = stays ? null : MessageStays,
        };
    }

    private static IslandView View(IslandKind kind, Text? text, params IslandAction[] buttons) => new(
        kind, text is { } t ? Texts.Get(t) : null, null, false, null, [.. buttons.Select(b => new IslandButton(b, Label(b)))], null);

    private static string Label(IslandAction action) => Texts.Get(action switch
    {
        IslandAction.Clear => Text.Clear,
        IslandAction.Undo => Text.Undo,
        IslandAction.Hide => Text.Hide,
        IslandAction.Show => Text.Show,
        IslandAction.Save => Text.Save,
        IslandAction.Stop => Text.Stop,
        IslandAction.Settings => Text.Settings,
        IslandAction.Retry => Text.Retry,
        IslandAction.Continue => Text.Continue,
        IslandAction.Connect => Text.Connect,
        IslandAction.SwitchAi => Text.SwitchAi,
        IslandAction.AllowMicrophone => Text.AllowMicrophone,
        IslandAction.SetUpSpeech => Text.SetUpSpeech,
        IslandAction.More => Text.More,
        IslandAction.ShowInFolder => Text.ShowInFolder,
        IslandAction.Board => Text.Board,
        IslandAction.Boards => Text.Boards,
        IslandAction.GoDeeper => Text.GoDeeper,
        _ => Text.Dismiss,
    });
}
