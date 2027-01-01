using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Testing;

/// <summary>Every state of the island with words as they really come, for the checks that take pictures of it.</summary>
internal static class Samples
{
    private const string Short = "This is the nucleus.";
    private const string Long = "The nucleus holds the cell's DNA, and the DNA tells every other part of the cell what to build and when to build it.";
    private const string VeryLong = Long + " That is why biologists call it the control centre: without it the cell cannot grow, repair itself or divide into two.";
    private const string HindiShort = "यह केंद्रक है।";
    private const string HindiLong = "केंद्रक में कोशिका का DNA होता है, और यही DNA कोशिका के हर हिस्से को बताता है कि क्या बनाना है और कब बनाना है। इसलिए क्षेत्र के वैज्ञानिक इसे नियंत्रण केंद्र कहते हैं।";

    /// <summary>Different words, so that a picture shows which lines are in sight.</summary>
    private const string HindiEnd = " इसके बिना कोशिका न बढ़ सकती है, न अपनी मरम्मत कर सकती है, और न ही दो नई कोशिकाओं में बँट सकती है। यही आख़िरी पंक्ति है।";

    /// <summary>How long the sentence takes that is too long to be seen at once.</summary>
    private static readonly TimeSpan Moves = TimeSpan.FromSeconds(2);

    public static IReadOnlyDictionary<string, IslandView> All { get; } = Make();

    private static IslandView Say(IslandNotice notice) => IslandLogic.Show(new(TeacherState.Idle), true, false, false, false, new(), notice: notice);

    private static Dictionary<string, IslandView> Make()
    {
        var made = new Dictionary<string, IslandView>
        {
            ["dot"] = Show(new(TeacherState.Idle)),
            ["line"] = Show(new(TeacherState.Idle), fullScreen: true),
            ["drawings"] = Show(new(TeacherState.Idle), hasDrawings: true),
            ["drawings-hidden"] = Show(new(TeacherState.Idle), hasDrawings: true, hidden: true),
            ["open"] = Show(new(TeacherState.Idle), open: true),
            ["open-drawings"] = Show(new(TeacherState.Idle), hasDrawings: true, open: true),
            ["offer"] = Show(new(TeacherState.Idle, OffersBoard: true)),
            ["offer-drawings"] = Show(new(TeacherState.Idle, OffersBoard: true), hasDrawings: true),
            ["offer-open-drawings"] = Show(new(TeacherState.Idle, OffersBoard: true), hasDrawings: true, open: true),
            ["board"] = Show(new(TeacherState.Idle), hasDrawings: true, onBoard: true),
            ["board-open"] = Show(new(TeacherState.Idle), hasDrawings: true, open: true, onBoard: true),
            ["saved"] = Say(new(Texts.Get(Text.Saved), CanShowFile: true)),
            ["save-failed"] = Say(new(Texts.Get(Text.SaveDiskFull), CanShowFile: false)),
            ["listening"] = Show(new(TeacherState.Listening)),
            ["thinking"] = Show(new(TeacherState.Thinking)),
            ["still-thinking"] = Show(new(TeacherState.StillThinking)),
            ["answer-drawing"] = Show(new(TeacherState.Answering)),
            ["answer-short"] = Answer(Short),
            ["answer-long"] = Answer(Long),
            ["answer-very-long"] = Answer(VeryLong),
            ["answer-hindi-short"] = Answer(HindiShort),
            ["answer-hindi-long"] = Answer(HindiLong),
            ["answer-moving"] = Show(new(TeacherState.Answering, new(HindiLong + HindiEnd, true, Moves))),
            ["answer-no-captions"] = Show(new(TeacherState.Answering, new(Short, true, TimeSpan.FromSeconds(2))), settings: new() { Captions = false }),
        };
        foreach (var problem in Enum.GetValues<TeacherProblem>())
        {
            made[$"problem-{problem}"] = Problem(problem, problem switch
            {
                TeacherProblem.UsageLimit => "You've used all your messages for now. Your limit resets at 3:40 pm.",
                TeacherProblem.Unknown => "The connection ended in the middle of a line.",
                _ => null,
            });
        }

        made["problem-UsageLimit-hindi"] = Problem(TeacherProblem.UsageLimit, "आपके सभी संदेश अभी के लिए समाप्त हो गए हैं। आपकी सीमा दोपहर 3:40 बजे फिर से शुरू होगी।");
        return made;
    }

    private static IslandView Answer(string sentence) =>
        Show(new(TeacherState.Answering, new(sentence, true, TimeSpan.FromMilliseconds(Math.Max(1500, 65 * sentence.Length)))));

    private static IslandView Problem(TeacherProblem problem, string? detail) => Show(new(
        TeacherState.Problem, Problem: problem, Detail: detail, CanRetry: true, CanContinue: problem == TeacherProblem.CutShort));

    private static IslandView Show(
        TeacherView teacher, bool hasDrawings = false, bool hidden = false, bool open = false, bool fullScreen = false, SarvSettings? settings = null,
        bool onBoard = false) =>
        IslandLogic.Show(teacher, hasDrawings, hidden, open, fullScreen, settings ?? new(), onBoard: onBoard);
}
