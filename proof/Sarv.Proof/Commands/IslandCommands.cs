using Sarv.Proof.Island;
using Sarv.Proof.Whole;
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
        new("whole", "", "Everything together with prepared answers: sound, drawings, saving, a page that scrolls (about 75 s, speaks aloud)", true,
            _ => WholeProof.WithoutAi()),
        new("whole --live", "<connection> <model> [questions|scroll]", "Fifteen recorded questions about our test page to an AI, timed (uses the plan, about 5 min, speaks aloud)", true,
            typed => WholeProof.Live(typed[0], typed[1], typed.ElementAtOrDefault(2))),
        new("whole --board", "[--apart]", "A spoken question to the blackboard and back with prepared answers, timed (covers the screen for 40 s, or with --apart nothing; speaks aloud)", true,
            typed => BoardWhole.Run(typed.Contains("--apart"))),
        new("whole --shorter", "[connection] [model]", "Notes on the blackboard, \"make the notes shorter\" and a wish for all answers, beside the screen; with prepared answers, or four questions to the AI (uses the plan, about 5 min)", true,
            typed => BoardChanges.Run(typed.ElementAtOrDefault(0), typed.ElementAtOrDefault(1))),
        new("whole --long", "", "Fifteen questions on one blackboard with prepared answers, beside the screen: memory, frames, and its file (about 5 min)", true, _ => BoardEvening.Long()),
        new("whole --lesson", "[connection] [model]", "Five questions on one blackboard, beside the screen, two kinds of wishes among them; with prepared answers, or to the AI (uses the plan, about 5 min)", true,
            typed => BoardEvening.Lesson(typed.ElementAtOrDefault(0), typed.ElementAtOrDefault(1))),
        new("whole --app", "<connection> <model> [--board]", "One question about our test page to the program that students get (uses the plan, about 40 s, speaks aloud)", true,
            typed => typed.Contains("--board") ? BoardWhole.Live(typed[0], typed[1]) : Task.FromResult(AppProof.Run(typed[0], typed[1]))),
        new("whole --idle", "", "What the app costs while nothing goes on (about 2 min)", true, _ => WholeProof.Idle()),

        // Started by commands that hold the turn already.
        new("island-back", "", "The window behind the island in its checks", false, Now(_ => BackWindow.Run())),
    ];
}
