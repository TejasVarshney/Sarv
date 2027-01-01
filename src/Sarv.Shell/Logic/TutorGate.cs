using System.Runtime.CompilerServices;
using Sarv.Core.Ai;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;

namespace Sarv.Shell.Logic;

/// <summary>
/// Stands before the AI, and lets nothing through to one that the student's age does not allow. Before the first start
/// has asked for the age, that is every AI.
/// </summary>
internal sealed class TutorGate(ITutor tutor, ISettingsStore settings) : ITutor
{
    /// <summary>While the first start lets the student try the keys, nothing goes to an AI.</summary>
    public bool IsTryingOut { get; set; }

    public Task PrepareAsync(bool forBoard, CancellationToken ct) => IsOpen(forBoard) ? tutor.PrepareAsync(forBoard, ct) : Task.CompletedTask;

    public async IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, [EnumeratorCancellation] CancellationToken ct)
    {
        if (!IsOpen(question.Board is not null))
        {
            throw new AiException(AiFailure.NotInstalled, "No AI is chosen that this age allows.");
        }

        await foreach (var command in tutor.AskAsync(question, ct))
        {
            yield return command;
        }
    }

    public ValueTask DisposeAsync() => tutor.DisposeAsync();

    private bool IsOpen(bool forBoard) =>
        !IsTryingOut && settings.Current is var now && AgeRules.Allowed(now.Age).Contains(now.Ai(forBoard).ConnectionId);
}
