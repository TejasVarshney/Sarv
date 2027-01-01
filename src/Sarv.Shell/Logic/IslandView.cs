using Sarv.Core.Teaching;

namespace Sarv.Shell.Logic;

/// <summary>What the pill looks like, apart from its words and buttons.</summary>
public enum IslandKind
{
    /// <summary>Nothing going on.</summary>
    Dot,

    /// <summary>The same in a full-screen app, at the very edge.</summary>
    Line,
    Listening,
    Thinking,

    /// <summary>The sentence of the answer.</summary>
    Caption,

    /// <summary>A sentence is spoken, but the student does not want it in writing.</summary>
    Speaking,
    Drawings,
    Open,
    Problem,

    /// <summary>Something was done, such as saving.</summary>
    Notice,
}

public enum IslandAction
{
    Clear,
    Undo,
    Hide,
    Show,
    Save,
    Stop,
    Settings,
    Retry,
    Continue,

    /// <summary>To the AI page, because the AI cannot be reached. <see cref="SwitchAi"/> goes there as well.</summary>
    Connect,
    SwitchAi,
    AllowMicrophone,
    SetUpSpeech,
    More,
    ShowInFolder,

    /// <summary>Opens the blackboard without a question.</summary>
    Board,

    /// <summary>Opens the blackboard with the list of boards to choose from.</summary>
    Boards,

    /// <summary>The last question again, on the blackboard.</summary>
    GoDeeper,

    /// <summary>Closes a problem that would stay otherwise.</summary>
    Dismiss,
}

/// <summary>Something the island says once, which the teacher has nothing to do with.</summary>
internal sealed record IslandNotice(string Text, bool CanShowFile);

/// <param name="Label">What it says, or what it is called when it shows only a sign.</param>
internal sealed record IslandButton(IslandAction Action, string Label);

/// <param name="Text">Null when there is nothing to say, or a <paramref name="Caption"/> says it.</param>
/// <param name="Detail">What the button More shows.</param>
/// <param name="GoesAwayAfter">Null when it stays until something else happens.</param>
internal sealed record IslandView(
    IslandKind Kind, string? Text, Caption? Caption, bool HasTextBox, string? Detail, IReadOnlyList<IslandButton> Buttons, TimeSpan? GoesAwayAfter)
{
    /// <summary>
    /// What a screen reader should say when this appears. Nothing while the student speaks, or it would be in the
    /// recording, and nothing that Sarv says aloud itself.
    /// </summary>
    public string? Announcement => Kind == IslandKind.Listening ? null : Caption is { IsSpoken: false } shown ? shown.Text : Text;

    public bool Equals(IslandView? other) =>
        other is not null && (Kind, Text, Caption, HasTextBox, Detail, GoesAwayAfter)
            == (other.Kind, other.Text, other.Caption, other.HasTextBox, other.Detail, other.GoesAwayAfter)
        && Buttons.SequenceEqual(other.Buttons);

    public override int GetHashCode() => HashCode.Combine(Kind, Text, Caption, Buttons.Count);
}
