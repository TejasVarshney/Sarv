using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 1b, and the blocks of stage 2, which are drawn with the same pen.</summary>
internal static class DrawingCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("hand", "<png>", "The handwriting with Hindi, formulas and small shapes, into a picture file", false, Now(typed => HandProof.ToFile(typed[0]))),
        new("hand --time", "", "How long a frame with 40 finished drawings takes", false, Now(_ => HandProof.Time())),
        new("board-blocks", "<png>", "Every kind of block on the dark and the light blackboard, into a picture file", false, Now(typed => BlocksProof.ToFile(typed[0]))),
        new("stage --self-test", "", "Keep drawings on two test pages while one scrolls and moves (about 40 s)", true, _ => StageProof.SelfTest()),
        new("stage --soak", "", "What 50 drawings cost while nothing moves (about 70 s)", true, _ => StageProof.Soak()),

        // Started by commands that hold the turn already.
        new("stage-window", "<x> <y> <width> <height> <seed>", "The window the stage commands test with", false, Now(typed =>
            typed.Select(int.Parse).ToArray() is [var x, var y, var width, var height, var seed] ? StageWindow.Run(x, y, width, height, seed) : 2)),
    ];
}
