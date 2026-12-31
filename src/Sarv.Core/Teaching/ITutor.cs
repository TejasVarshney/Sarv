using Sarv.Core.Ai;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Core.Teaching;

/// <param name="GoesOn">
/// The answer to this question stopped halfway, and the student wants the rest. How to ask for that, and in which
/// language, is up to the tutor.
/// </param>
/// <param name="AlreadyDrawn">What earlier answers left on the screen, in pixels of the picture.</param>
/// <param name="HeardLast">
/// The sentences of the answer before this one that the student heard or read. The AI may have given more, when the
/// student interrupted it.
/// </param>
public sealed record TutorQuestion(
    string Text, bool GoesOn, ScreenPicture Picture, IReadOnlyList<ScriptCommand> AlreadyDrawn, IReadOnlyList<string> HeardLast);

/// <summary>Everything about asking an AI: which one, its instructions, the level, and what was said before.</summary>
public interface ITutor : IAsyncDisposable
{
    /// <summary>Gets ready, so that the next question is quick. Safe to call often, also during an answer.</summary>
    Task PrepareAsync(CancellationToken ct);

    /// <summary>The answer's commands as they arrive, with places in pixels of the picture. One question at a time.</summary>
    /// <exception cref="AiException">The answer failed. Commands already given stay valid.</exception>
    IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, CancellationToken ct);
}
