namespace Sarv.Ink;

/// <summary>The colours of a blackboard, each as #RRGGBB.</summary>
/// <param name="Dot">The dots of the board, already mixed with <paramref name="Board"/>: on the dark one, white at 13%.</param>
/// <param name="Text">Also for what is drawn in a sketch.</param>
/// <param name="Student">For everything the student writes.</param>
public sealed record Chalk(
    string Board, string Dot, string Text, string Heading, string Fact, string Term, string Formula, string Student)
{
    public static Chalk Dark { get; } =
        new("#14211F", "#333E3C", "#F2EFE4", "#FFD479", "#8FE3B0", "#8CC8FF", "#FFFFFF", "#FFB3C7");

    public static Chalk Light { get; } =
        new("#F8F6EF", "#D9D7D0", "#26332F", "#8F5200", "#136B40", "#1B5BA3", "#0E1614", "#A82A55");
}
