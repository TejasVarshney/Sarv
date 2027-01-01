using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Core.Boards;

/// <summary>What the AI is told about the board.</summary>
/// <param name="Talk">
/// Every question asked on it and every sentence said, from its first day on, with nothing left out. An AI that does not
/// know the board learns from this alone what was said there.
/// </param>
public sealed record BoardSight(
    Guid Id, string Title, IReadOnlyList<(string Id, Writer By, ScriptCommand Content)> Blocks, IReadOnlyList<TalkLine> Talk);

/// <summary>The blackboard on the screen, for the teacher. Any thread may use it.</summary>
public interface IBoardStage : IDisposable
{
    /// <summary><see cref="IsOpen"/>, <see cref="Monitor"/>, <see cref="Sight"/> or <see cref="CanKeepScreen"/> changed. Comes on any thread.</summary>
    event Action? Changed;

    bool IsOpen { get; }

    /// <summary>The monitor it is open on.</summary>
    MonitorInfo? Monitor { get; }

    BoardSight Sight { get; }

    /// <summary>
    /// Whether Esc is meant for the board, as the windows are now. Not while the student sees another window that has the
    /// keyboard: one above the board, or beside it on another monitor.
    /// </summary>
    bool OwnsEscape { get; }

    /// <summary>
    /// Whether the student is putting a word together in a text box on the board, as when Hindi is typed in Latin letters.
    /// Esc takes back only that word then, so it is not for the board, nor for an answer.
    /// </summary>
    bool IsComposing { get; }

    /// <summary>
    /// The teacher's: ends an answer that is still coming, and says when it is over. The stage waits for it before it puts
    /// another board in the place of this one, or the answer would go on there.
    /// </summary>
    Func<Task>? EndsAnswer { set; }

    /// <summary>Shows the last board of this run, or a new one. Ends when it is on the screen.</summary>
    /// <param name="from">What the student saw when they asked.</param>
    Task OpenAsync(MonitorInfo monitor, ScreenPicture? from, CancellationToken ct);

    /// <summary>Whether there is a picture of the screen that is not on the board yet.</summary>
    bool CanKeepScreen { get; }

    /// <summary>
    /// What the student saw when the board was opened, for their first question on it: as long as nothing is on the board, and
    /// nobody has answered there. Null while another window lies over the board, for then they may mean that one.
    /// </summary>
    ScreenPicture? OpenedFrom { get; }

    /// <summary>Puts the picture of the screen on the board. Until then it is only in memory.</summary>
    void KeepScreen();

    /// <summary>
    /// Writes one block, or changes one, and ends when it is written. Cancelling finishes the block at once, so that
    /// nothing stays half written.
    /// </summary>
    Task WriteAsync(Guid answer, ScriptCommand command, CancellationToken ct);

    /// <summary>Call it for every question on the board and every sentence of the answers, see <see cref="BoardSight.Talk"/>.</summary>
    void AddTalk(TalkLine line);

    void Undo();

    /// <summary>Starts a new board. The old one is kept.</summary>
    void StartNew();

    /// <summary>
    /// Takes away what lies over the board: an open text box, which then leaves everything as it was, or else the list of
    /// boards or the choice of how to export. False when there is none of them.
    /// </summary>
    bool Escape();

    /// <summary>
    /// The student wants to see the open board, which may be behind another window by now, or has an answer on it that they
    /// asked for. By itself it never comes above one.
    /// </summary>
    void ComeToFront();

    void Close();
}
