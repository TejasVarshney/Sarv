using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 1b.</summary>
internal static class DrawingCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("hand", "<png>", "The handwriting with Hindi, formulas and small shapes, into a picture file", false, Now(typed => HandProof.ToFile(typed[0]))),
        new("hand --time", "", "How long a frame with 40 finished drawings takes", false, Now(_ => HandProof.Time())),
    ];
}
