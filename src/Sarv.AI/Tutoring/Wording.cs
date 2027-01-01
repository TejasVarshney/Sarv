using System.Globalization;
using System.Text.RegularExpressions;
using Sarv.Core.Boards;
using Sarv.Core.Script;
using Sarv.Core.Teaching;

namespace Sarv.AI.Tutoring;

/// <summary>Puts a question into words for the AI, with what it has to know besides.</summary>
internal static partial class Wording
{
    private const int MostDrawn = 30;
    private const int MostBlocks = 60;

    /// <param name="size">The size of the picture, when it is not the one in the instructions.</param>
    /// <param name="summary">What was said earlier, for an AI that does not know it.</param>
    /// <param name="talk">What was said on the board earlier, for an AI that does not know it.</param>
    /// <param name="isAnotherBoard">Whether its last question was on a board, but not on this one.</param>
    /// <param name="memory">Already told what the student heard last.</param>
    public static string Of(
        TutorQuestion question, (int Width, int Height)? size, string? summary, IReadOnlyList<TalkLine> talk, bool isAnotherBoard, Memory memory)
    {
        var notes = new List<string>();
        if (size is { } s)
        {
            notes.Add($"This picture is {s.Width}x{s.Height} pixels.");
        }

        if (talk.Count > 0)
        {
            notes.Add("Said on this board before:\n" + string.Join('\n', talk.Select(t => $"{(t.IsStudent ? "Student" : "You")}: {t.Text.ReplaceLineEndings(" ")}")));
        }

        if (!string.IsNullOrEmpty(summary))
        {
            notes.Add($"Earlier in this lesson:\n{summary}");
        }

        if (question.Board is { } board)
        {
            var older = Math.Max(0, board.Blocks.Count - MostBlocks);
            if (isAnotherBoard)
            {
                // The blocks of every board are called b1, b2 and so on.
                notes.Add("This is another board than before, and " + (older == 0 ? "only the blocks listed here exist." : "no block of that one is on it."));
            }

            var without = older switch
            {
                0 => "",
                1 => ", without the oldest block, which is still there",
                _ => $", without the {older} oldest blocks, which are still there",
            };
            notes.Add(board.Blocks.Count > 0 ? $"On the board now{without}:\n" + string.Join('\n', board.Blocks.Skip(older).Select(Line)) : "The board is empty.");
        }
        else if (question.AlreadyDrawn.Count > 0)
        {
            notes.Add("Already drawn:\n" + string.Join('\n', question.AlreadyDrawn.TakeLast(MostDrawn).Select(Line)));
        }

        if (question.GoesOn)
        {
            var heard = string.Join(' ', memory.HeardOf(question.Text) ?? question.HeardLast);
            notes.Add(heard.Length > 0
                ? $"Go on with your answer to \"{question.Text}\", which stopped halfway. The student heard this much: \"{heard}\". "
                    + "Give only what comes after that last sentence, in the language of that question."
                : $"Your answer to \"{question.Text}\" stopped before the student heard anything; they heard nothing of it. "
                    + "Give it now, in the language of that question.");
            return string.Join("\n\n", notes);
        }

        if (memory.Interrupted is { } last)
        {
            notes.Add($"The student interrupted your answer to \"{last.Question}\". "
                + (last.Heard.Count > 0 ? $"They heard only: \"{string.Join(' ', last.Heard)}\"." : "They heard nothing of it."));
        }

        notes.Add(notes.Count > 0 ? $"The student now asks: {question.Text}" : question.Text);
        return string.Join("\n\n", notes);
    }

    private static string Line((string Id, Writer By, ScriptCommand Content) block) =>
        $"{block.Id} {ScriptWriter.Line(block.Content)}{(block.By == Writer.Student ? " (by the student)" : "")}";

    /// <summary>The command in whole pixels: the screen's own places do not fall on the picture's.</summary>
    private static string Line(ScriptCommand command) => Fraction().Replace(
        ScriptWriter.Line(command),
        number => Math.Round(double.Parse(number.Value, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture));

    [GeneratedRegex(@"(?<=[\[,])-?\d+\.\d+(E-?\d+)?(?=[\],])")]
    private static partial Regex Fraction();
}
