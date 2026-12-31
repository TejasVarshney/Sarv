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
    Unknown,
}

/// <summary>What the student should see of the teacher now.</summary>
/// <param name="Caption">The sentence being spoken, or null.</param>
/// <param name="Problem">Set exactly when the state is <see cref="TeacherState.Problem"/>.</param>
/// <param name="Detail">More about the problem, such as the provider's own words.</param>
/// <param name="CanContinue">Whether the AI can go on from where the answer stopped.</param>
public sealed record TeacherView(
    TeacherState State, string? Caption = null, TeacherProblem? Problem = null, string? Detail = null,
    bool CanRetry = false, bool CanContinue = false);
