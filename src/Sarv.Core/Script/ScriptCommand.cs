using Sarv.Core.Geometry;

namespace Sarv.Core.Script;

/// <summary>The drawing-script format every AI answers in. It is described in docs/script-format.md.</summary>
public static class ScriptFormat
{
    public const int Version = 2;
}

/// <summary>One line of an answer. There is deliberately no command that clears drawings: only the student clears.</summary>
public abstract record ScriptCommand;

public sealed record Say(string Text) : ScriptCommand;

/// <param name="Target">The name of the thing on screen this belongs to, so the shape can snap to its edges.</param>
public sealed record Circle(Pt Center, double Rx, double Ry, string? Label, string? Target) : ScriptCommand;

/// <param name="Filled">True for a highlight.</param>
public sealed record Box(RectD Rect, bool Filled, string? Label, string? Target) : ScriptCommand;

public sealed record Underline(Pt From, Pt To, string? Target) : ScriptCommand;

public enum PolylineKind
{
    Arrow,
    Line,
    Path,
}

public sealed record Polyline(PolylineKind Kind, IReadOnlyList<Pt> Points, bool Closed, string? Label) : ScriptCommand;

public sealed record WrittenText(string Text, Pt At) : ScriptCommand;

/// <param name="To">What the label points at, if it needs a line.</param>
public sealed record PointedLabel(string Text, Pt At, Pt? To) : ScriptCommand;

public sealed record OpenBoard : ScriptCommand;

/// <summary>The board would help, but the student did not ask for it. The app only offers it.</summary>
public sealed record OfferBoard : ScriptCommand;

/// <summary>Writes a block of the board anew.</summary>
/// <param name="To">A command for which <see cref="Boards.Blackboard.IsBlock"/> is true.</param>
public sealed record Change(string Block, ScriptCommand To) : ScriptCommand;

/// <summary>How the student wants all answers from now on, in a few words.</summary>
public sealed record Prefer(string Text) : ScriptCommand;

public enum BoardTextKind
{
    Heading,
    Note,
    Fact,
}

public sealed record BoardText(BoardTextKind Kind, string Text) : ScriptCommand;

public sealed record Definition(string Term, string Meaning) : ScriptCommand;

public sealed record Formula(string Latex, string? Note) : ScriptCommand;

public sealed record Table(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows) : ScriptCommand;

public sealed record Steps(IReadOnlyList<string> Items) : ScriptCommand;

/// <param name="Commands">Screen commands only, in the sketch's own coordinates.</param>
public sealed record Sketch(double Width, double Height, IReadOnlyList<ScriptCommand> Commands) : ScriptCommand;

public sealed record Picture(string Search, string Caption) : ScriptCommand;

public enum GenerateKind
{
    Model3D,
    Model2D,
    Simulation,
}

/// <summary>What a model or simulation must show, for the request that builds it.</summary>
public sealed record Brief(
    string Title, string Purpose, string Level, IReadOnlyList<string> MustInclude, IReadOnlyList<string> Interactions);

public sealed record Generate(GenerateKind Kind, Brief Brief) : ScriptCommand;

public enum QuestionType
{
    Choice,
    Short,
    Diagram,
    Recall,
}

public sealed record Question(
    string Id, QuestionType Type, string Text, IReadOnlyList<string> Options, string Answer, string Hint) : ScriptCommand;

public sealed record Feedback(string Id, bool Correct, string Text) : ScriptCommand;

public sealed record QuizResult(int Score, int Total, IReadOnlyList<string> WeakTopics) : ScriptCommand;
