using static Sarv.Proof.Commands.ProofCommand;

namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 1c.</summary>
internal static class WindowsCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("keys", "", "Show for 60 s what holding Ctrl+Alt, tapping it and Esc do, for a person to try", false, Now(_ => KeysProof.Run(TimeSpan.FromSeconds(60)))),
        new("microphone", "", "Open and close the default microphone 10 times, timed; no sound is kept", true, _ => SoundProof.Microphone()),
        new("speak", "", "Time Windows' own voices with ten sentences; one short one is heard", true, _ => SoundProof.Speak()),
    ];
}
