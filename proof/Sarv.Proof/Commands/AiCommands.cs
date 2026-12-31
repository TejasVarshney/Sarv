namespace Sarv.Proof.Commands;

/// <summary>The commands of stage 1d.</summary>
internal static class AiCommands
{
    public static IReadOnlyList<ProofCommand> All { get; } =
    [
        new("apart", "<codex|claude-code>", "Ask one short question beside notes that say to answer BANANA; they must change nothing", false,
            typed => ApartProof.Run(typed[0])),
        new("test-picture", "<png>", "Draw the picture that is built into the app for testing an AI", false, ProofCommand.Now(typed =>
        {
            Pictures.HousePicture.Save(typed[0]);
            return 0;
        })),
    ];
}
