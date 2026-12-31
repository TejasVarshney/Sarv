using System.Globalization;
using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

internal static class Stage0Commands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("overlay", "", "Check the see-through window by measurement (about 25 s)", true, Now(_ => OverlayProof.Run())),
        new("overlay --watch", "<seconds>", "Keep drawing over whatever is on screen, for a person to judge", true,
            Now(typed => OverlayProof.Watch(Seconds(typed[0])))),
        new("capture", "", "Check that the screen can be read without the drawings (about 25 s)", true, Now(_ => CaptureProof.Run())),
        new("capture --watch", "", "Take 20 pictures slowly, so a person can look for flicker", true, Now(_ => CaptureProof.Watch())),
        new("scroll --self-test", "", "Follow a test page that scrolls itself, with known positions (about 30 s)", true, Now(_ => ScrollProof.SelfTest())),
        new("scroll", "", "Follow the spot under the pointer for 30 s while a person scrolls", true, Now(_ => ScrollProof.Run(TimeSpan.FromSeconds(30)))),
        new("draw", "", "Draw one of each screen command, until a person clicks Clear (2 minutes at most)", true, Now(_ => DrawProof.OnScreen())),
        new("draw --file", "<png> <seconds>", "The same drawing after that time, into a picture file", false,
            Now(typed => DrawProof.ToFile(typed[0], Seconds(typed[1])))),
        new("make-picture", "<png>", "Draw the plant cell used by the ask proof", false, Now(typed =>
        {
            PictureFile.Save(typed[0], PlantCell.Width, PlantCell.Height, PlantCell.Draw);
            return 0;
        })),
        new("speech --record", "", "Record five questions, and ask the person whether they were heard right", true, _ => SpeechProof.Record(again: false)),
        new("speech --judge", "", "Ask the same about the recordings that exist", false, _ => SpeechProof.Record(again: true)),
        new("speech", "", "Read every recording with both speech models, timed", true, _ => SpeechProof.Compare()),
        new("ask", "<model> [--typed]", "Ask Claude Code the recorded questions about the plant cell, timed; or typed ones, without speech recognition", true,
            typed => AskProof.Run(typed[0], typed.Contains("--typed"))),
        new("circles", "<model>...", "How exactly each AI circles the parts, for two picture sizes; the screen is not used", false, typed => CircleProof.Run(typed)),

        // Started by commands that hold the turn already.
        new("test-window", "<picture>", "The window other commands test with", false,
            Now(typed => TestWindow.Run(Enum.Parse<TestPicture>(typed[0], ignoreCase: true)))),
    ];

    private static TimeSpan Seconds(string typed) => TimeSpan.FromSeconds(double.Parse(typed, CultureInfo.InvariantCulture));
}
