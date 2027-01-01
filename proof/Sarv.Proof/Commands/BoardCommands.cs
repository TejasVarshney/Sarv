using Sarv.Proof.Boards;
using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 2. Build src/Sarv.Shell first: they start the app's own program.</summary>
internal static class BoardCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("board", "", "Open the blackboard, write on it and close it, timed (covers the screen for 20 s)", true, Now(_ => BoardProof.Run())),
        new("board --app", "", "The blackboard in the program that students get: open, close, from the list, export, quit, start again, open again (covers the screen for 30 s)", true, Now(_ => BoardAppProof.Run())),
        new("board --pictures", "[hand|export]", "Save pictures of the blackboard and lose its graphics card, beside the screen: nothing can be seen (about 100 s, or less for only the student's hand or only the export)", true,
            Now(args => BoardPictures.Run(args is [var only] ? only : null))),
        new("pictures", "", "Ask Wikipedia for the pictures of ten topics and draw them with their captions (uses the internet)", false,
            _ => FoundPicturesProof.RunAsync(again: false)),
        new("pictures --again", "", "Choose from the answers of the last run once more, without asking", false, _ => FoundPicturesProof.RunAsync(again: true)),
    ];
}
