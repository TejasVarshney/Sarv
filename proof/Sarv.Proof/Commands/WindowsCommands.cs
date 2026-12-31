using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 1c.</summary>
internal static class WindowsCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("keys", "", "Show for 60 s what holding Ctrl+Alt, tapping it and Esc do, for a person to try", false, Now(_ => KeysProof.Run(TimeSpan.FromSeconds(60)))),
        new("microphone", "", "Open and close the default microphone 10 times, timed; no sound is kept", true, _ => SoundProof.Microphone()),
        new("microphone --pause", "", "Whether the voice reaches the headset, and whether its microphone hears that after a pause (about 150 s, speaks aloud)", true, _ => SoundDevicesProof.Run()),
        new("speak --kokoro", "", "Have Kokoro read sentences in English and Hindi, and our speech recognizer write down what it hears; nothing is played", true, _ => KokoroProof.Run()),
        new("speak", "", "Time Windows' own voices with ten sentences; one short one is heard", true, _ => SoundProof.Speak()),
        new("picture", "", "Check that neither drawings nor passwords are in the picture for the AI", true, typed => PictureProof.Run(typed.FirstOrDefault())),
        new("picture --browser", "", "The same for password fields on a page of ours in Edge (about 25 s)", true, _ => BrowserPasswordProof.Run()),

        new("capture --sure", "", "As capture, but counts only pictures with the drawing in sight before and after (about 60 s)", true, _ => Task.FromResult(SureCaptureProof.Run())),
        // Started by a command that holds the turn already.
        new("password-page", "<still|moving>", "The page that picture tests with", false, Now(typed => PasswordPage.Run(typed[0] == "moving"))),
    ];
}
