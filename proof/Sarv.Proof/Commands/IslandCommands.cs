using Sarv.Proof.Island;
using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 1e. Build src/Sarv.Shell first: they start the app's own program.</summary>
internal static class IslandCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("island", "[window|motion]", "Check the island's window by measurement, or one half of it (about 40 s)", true,
            Now(typed => IslandProof.Run(typed.FirstOrDefault()))),
        new("island --pictures", "[1|1.25|2|small]", "Save a picture of every state of the island, for all scalings or one (about 20 s each)", true,
            Now(typed => IslandPictures.Run(typed.FirstOrDefault()))),
        new("island --windows", "", "Save pictures of the settings and the first start (about 30 s)", true, Now(_ => WindowPictures.Run())),
        new("island --private", "", "Check that no window of Sarv is in a picture of the screen (about 15 s)", true, Now(_ => PrivateProof.Run())),
        new("island --demo", "", "Lead the app through every state of the island, also in full screen and with the keyboard (about 60 s)", true,
            Now(_ => DemoProof.Run())),
        new("island --start", "", "Start the app twice, with its settings held, and quit it, in a folder of its own (about 30 s)", true,
            Now(_ => StartProof.Run())),

        // Started by commands that hold the turn already.
        new("island-back", "", "The window behind the island in its checks", false, Now(_ => BackWindow.Run())),
    ];
}
