using Sarv.Core.Ai;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Core.Teaching;

/// <param name="AlreadyDrawn">What earlier answers left on the screen, in pixels of the picture.</param>
public sealed record TutorQuestion(string Text, ScreenPicture Picture, IReadOnlyList<ScriptCommand> AlreadyDrawn);

/// <summary>Everything about asking an AI: which one, its instructions, the level, and what was said before.</summary>
public interface ITutor : IAsyncDisposable
{
    /// <summary>Gets ready, so that the next question is quick. Safe to call often.</summary>
    Task PrepareAsync(CancellationToken ct);

    /// <summary>The answer's commands as they arrive, with places in pixels of the picture. One question at a time.</summary>
    /// <exception cref="AiException">The answer failed. Commands already given stay valid.</exception>
    IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, CancellationToken ct);
}
