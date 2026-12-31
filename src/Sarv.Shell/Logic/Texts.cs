using System.Globalization;

namespace Sarv.Shell.Logic;

/// <summary>Every text the app shows, by its name in Strings/en-US/Resources.resw.</summary>
internal enum Text
{
    Listening,
    Thinking,
    StillThinking,
    Drawing,
    AskAnything,

    NothingHeard,
    NoMicrophone,
    MicrophoneBlocked,
    MicrophoneInUse,
    SpeechModelMissing,
    ScreenUnavailable,
    NotConnected,
    Offline,
    UsageLimit,
    Refused,
    CutShort,
    NothingUsable,
    TooSlow,
    Unknown,

    Clear,
    Undo,
    Hide,
    Show,
    Save,
    Stop,
    Settings,
    Retry,
    Continue,
    Connect,
    SwitchAi,
    AllowMicrophone,
    SetUpSpeech,
    More,
    Dismiss,

    PenPink,
    PenOrange,
    PenGold,
    PenGreen,
    PenBlue,
    PenViolet,

    NotSaved,
    YourAi,
    WhatIsSent,
}

internal static class Texts
{
    /// <summary>Gives the text with this name in the student's language. The app sets it when it starts.</summary>
    public static Func<string, string> Source { get; set; } = name => name;

    /// <param name="parts">What to put in the places marked {0}, {1} and so on.</param>
    public static string Get(Text text, params object[] parts) => Fill(Source(text.ToString()), parts);

    internal static string Fill(string text, params object[] parts) =>
        parts.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, parts);
}
