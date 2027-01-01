namespace Sarv.Core.Teaching;

public enum TeacherState
{
    Idle,
    Listening,
    Thinking,
    StillThinking,
    Answering,
    Problem,
}

public enum TeacherProblem
{
    NothingHeard,
    NoMicrophone,
    MicrophoneBlocked,
    MicrophoneInUse,
    SpeechModelMissing,
    ScreenUnavailable,
    AiNotConnected,
    AiSignedOut,
    Offline,
    UsageLimit,
    Refused,

    /// <summary>The answer stopped halfway.</summary>
    CutShort,

    /// <summary>The answer had nothing that can be said or drawn.</summary>
    NothingUsable,
    TooSlow,
    BoardUnavailable,
    Unknown,
}

/// <summary>Who wanted the board.</summary>
public enum BoardWish
{
    /// <summary>The student, with their question.</summary>
    Asked,
    ByAi,
    Button,
}

/// <param name="IsSpoken">False when there is no sound: muted, no voice for the language, or no sound device. Then it must be shown.</param>
/// <param name="Length">How long the sentence takes, for a caption that moves along.</param>
public sealed record Caption(string Text, bool IsSpoken, TimeSpan Length);

/// <summary>What the student should see of the teacher now.</summary>
/// <param name="Caption">The newest sentence, or null.</param>
/// <param name="Problem">Set exactly when the state is <see cref="TeacherState.Problem"/>.</param>
/// <param name="Detail">More about the problem, such as the provider's own words.</param>
/// <param name="CanContinue">Whether the AI can go on from where the answer stopped.</param>
/// <param name="OffersBoard">The AI thinks that the board would help with the last question. <see cref="Teacher.GoDeeper"/> takes the offer.</param>
public sealed record TeacherView(
    TeacherState State, Caption? Caption = null, TeacherProblem? Problem = null, string? Detail = null,
    bool CanRetry = false, bool CanContinue = false, bool OffersBoard = false);
