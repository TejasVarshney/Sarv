using Sarv.Core.Settings;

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
        new("picture-set --draw", "", "Draw the twenty pictures, and again with the true places marked", false, ProofCommand.Now(_ => PictureSetProof.Draw())),
        new("picture-set --judge", "<name>", "Judge answers that were stored before, without asking", false, ProofCommand.Now(typed => PictureSetProof.JudgeFile(typed[0]))),
        new("picture-set", "<connection> <model> <name>", "Ask 60 questions about the twenty pictures and store the answers under that name (uses the plan)", false,
            typed => PictureSetProof.AskAll(typed[0], typed[1], typed[2])),
        new("lessons", "<connection> <model> <level> <name>", "Ask four questions that need explaining, and store the drawn answers as pictures (uses the plan)", false,
            typed => PictureSetProof.Lessons(typed[0], typed[1], Enum.Parse<Level>(typed[2]), typed[3])),
        new("board-lessons --judge", "<name>", "Count and draw lessons that were stored before, without asking", false, ProofCommand.Now(typed => BoardLessonsProof.Judge(typed[0]))),
        new("board-lessons", "<connection> <model> <level> <name>", "Ask for four lessons on the blackboard, count what is in them and draw them as pictures (uses the plan)", false,
            typed => BoardLessonsProof.Run(typed[0], typed[1], Enum.Parse<Level>(typed[2]), typed[3])),
        new("levels", "<connection> <model>", "Ask one question at five levels and print the answers as text (uses the plan)", false,
            typed => PictureSetProof.Levels(typed[0], typed[1])),
    ];
}
