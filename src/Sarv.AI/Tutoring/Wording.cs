using System.Globalization;
using System.Text.RegularExpressions;
using Sarv.Core.Script;
using Sarv.Core.Teaching;

namespace Sarv.AI.Tutoring;

/// <summary>Puts a question into words for the AI, with what it has to know besides.</summary>
internal static partial class Wording
{
    private const int MostDrawn = 30;

    /// <param name="size">The size of the picture, when it is not the one in the instructions.</param>
    /// <param name="summary">What was said earlier, for an AI that does not know it.</param>
    /// <param name="interrupted">The question before, when its answer was interrupted.</param>
    public static string Of(TutorQuestion question, (int Width, int Height)? size, string? summary, string? interrupted)
    {
        var notes = new List<string>();
        if (size is { } s)
        {
            notes.Add($"This picture is {s.Width}x{s.Height} pixels.");
        }

        if (!string.IsNullOrEmpty(summary))
        {
            notes.Add($"Earlier in this lesson:\n{summary}");
        }

        if (question.AlreadyDrawn.Count > 0)
        {
            notes.Add("Already drawn:\n" + string.Join('\n', question.AlreadyDrawn.TakeLast(MostDrawn).Select(Line)));
        }

        var heard = string.Join(' ', question.HeardLast.Distinct());
        if (question.GoesOn)
        {
            notes.Add(heard.Length > 0
                ? $"Go on with your answer to \"{question.Text}\", which stopped halfway. The student heard this much: \"{heard}\". "
                    + "Give only what comes after that last sentence, in the language of that question."
                : $"Your answer to \"{question.Text}\" stopped before the student heard anything; they heard nothing of it. "
                    + "Give it now, in the language of that question.");
            return string.Join("\n\n", notes);
        }

        if (interrupted is not null)
        {
            notes.Add($"The student interrupted your answer to \"{interrupted}\". "
                + (heard.Length > 0 ? $"They heard only: \"{heard}\"." : "They heard nothing of it."));
        }

        notes.Add(notes.Count > 0 ? $"The student now asks: {question.Text}" : question.Text);
        return string.Join("\n\n", notes);
    }

    /// <summary>The command in whole pixels: the screen's own places do not fall on the picture's.</summary>
    private static string Line(ScriptCommand command) => Fraction().Replace(
        ScriptWriter.Line(command),
        number => Math.Round(double.Parse(number.Value, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture));

    [GeneratedRegex(@"(?<=[\[,])-?\d+\.\d+(E-?\d+)?(?=[\],])")]
    private static partial Regex Fraction();
}
