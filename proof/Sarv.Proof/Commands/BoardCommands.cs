using Sarv.Proof.Boards;
using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 2. Build src/Sarv.Shell first: they start the app's own program.</summary>
internal static class BoardCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("board", "", "Open the blackboard, write on it, lose the graphics card and close it, timed, with pictures (covers the screen for 30 s)", true,
            Now(_ => BoardProof.Run())),
    ];
}
