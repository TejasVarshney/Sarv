using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Core.Scenes;

/// <summary>
/// The drawings on the screen. Any thread may use it. All places given to it are screen pixels as they were in the
/// answer's picture; the stage finds out where that spot is by now.
/// </summary>
public interface IDrawingStage : IDisposable
{
    /// <summary><see cref="HasDrawings"/>, <see cref="Hidden"/> or <see cref="Items"/> changed. Comes on any thread.</summary>
    event Action? Changed;

    bool HasDrawings { get; }

    bool Hidden { get; set; }

    /// <summary>
    /// Call before the AI is asked. The picture says how the page looked and where the windows were when the student
    /// asked; since then they may have scrolled or moved them. It must return at once.
    /// </summary>
    void Begin(Guid answer, ScreenPicture picture);

    /// <summary>
    /// Draws one screen command and ends when the pen has finished. Cancelling completes this drawing at once, so that
    /// nothing stays half drawn, and ends the task normally. It does nothing when Clear or Undo has removed the answer.
    /// The call itself must return at once: work goes to the stage's own thread.
    /// </summary>
    Task DrawAsync(Guid answer, ScriptCommand command, CancellationToken ct);

    /// <summary>
    /// No more drawings of this answer will come, or none ever did. What only serves to place new ones, such as an
    /// answer's picture when nothing was drawn on it, can go. It may come after the answer was removed.
    /// </summary>
    void End(Guid answer);

    /// <summary>Whether this area shows the same thing, at the same place, as it did in the answer's picture.</summary>
    bool IsUnmoved(Guid answer, RectD area);

    /// <summary>Removes the newest answer that has drawings.</summary>
    void UndoLast();

    /// <summary>Removes this answer, also while it is being drawn.</summary>
    void Remove(Guid answer);

    /// <summary>Removes every answer, also one that is still being drawn.</summary>
    void Clear();

    /// <summary>What is drawn and where it is now, for telling the AI and for saving.</summary>
    IReadOnlyList<DrawnItem> Items { get; }
}

public enum DrawnState
{
    Visible,

    /// <summary>Its place on the page cannot be found.</summary>
    Faint,
    ScrolledAway,

    /// <summary>Its window is minimised or covered.</summary>
    WindowHidden,
    WindowClosed,
}

/// <param name="Command">Where it is now, in screen pixels.</param>
/// <param name="AsMade">Where it is in the picture it was made on, in screen pixels.</param>
/// <param name="Picture">The picture it was made on.</param>
public sealed record DrawnItem(Guid Answer, ScriptCommand Command, ScriptCommand AsMade, DrawnState State, ScreenPicture Picture)
{
    /// <summary>Whether the student sees it, unless all drawings are hidden.</summary>
    public bool IsInSight => State is DrawnState.Visible or DrawnState.Faint;
}
