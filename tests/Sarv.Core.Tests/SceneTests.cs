using System.Text.Json;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;

namespace Sarv.Core.Tests.Scenes;

public class SceneTests
{
    private static readonly Circle C = new(new(10, 20), 30, 40, "Nucleus", "Save");

    [Fact]
    public void Undo_removes_the_whole_last_answer()
    {
        var s = new Scene();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        s.Add(first, C, null);
        s.Add(second, C, null);
        s.Add(second, C, null);
        Assert.True(s.UndoLastAnswer());
        Assert.Equal(first, Assert.Single(s.Items).AnswerId);
    }

    [Fact]
    public void Undo_and_clear_on_an_empty_scene_change_nothing()
    {
        var s = new Scene();
        var changes = 0;
        s.Changed += () => changes++;
        Assert.False(s.UndoLastAnswer());
        s.Clear();
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Every_change_is_announced()
    {
        var s = new Scene();
        var changes = 0;
        s.Changed += () => changes++;
        s.Add(Guid.NewGuid(), C, null);
        s.UndoLastAnswer();
        s.Add(Guid.NewGuid(), C, null);
        s.Clear();
        Assert.Equal(4, changes);
        Assert.Empty(s.Items);
    }

    [Fact]
    public void A_list_of_items_taken_earlier_does_not_change()
    {
        var s = new Scene();
        s.Add(Guid.NewGuid(), C, null);
        var before = s.Items;
        s.Clear();
        Assert.Single(before);
    }

    [Fact]
    public void Every_command_survives_saving() =>
        Assert.Equal(Sample().Items.Select(Describe), SceneFile.Read(SceneFile.Write(Sample())).Items.Select(Describe));

    [Fact]
    public void The_sample_has_every_kind_of_command() => Assert.Equal(
        typeof(ScriptCommand).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(ScriptCommand))).Select(t => t.Name).Order(),
        Sample().Items.Select(i => i.Command.GetType().Name).Distinct().Order());

    [Fact]
    public void Another_version_is_refused()
    {
        var newer = SceneFile.Write(Sample()).Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal);
        Assert.Contains("\"version\":2", newer);
        Assert.Throws<NotSupportedException>(() => SceneFile.Read(newer));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":1,\"items\":[{\"id\":\"x\"}]}")]
    public void A_damaged_file_is_reported_as_damaged(string json) => Assert.Throws<InvalidDataException>(() => SceneFile.Read(json));

    [Fact]
    public void One_unreadable_drawing_does_not_lose_the_others()
    {
        var s = Sample();
        s.Add(Guid.NewGuid(), new Box(new(1568, 100, 0, 30), true, null, null), null);
        s.Add(Guid.NewGuid(), new Say("last"), null);
        var read = SceneFile.Read(SceneFile.Write(s), out var skipped);
        Assert.Equal(Sample().Items.Count + 1, read.Items.Count);
        Assert.Equal(new Say("last"), read.Items[^1].Command);
        Assert.Contains("size", Assert.Single(skipped).Reason);
    }

    /// <summary>One or more of every command.</summary>
    internal static Scene Sample()
    {
        var s = new Scene();
        var answer = new Guid("9b2f7f0e-0000-0000-0000-000000000001");
        var anchor = new Anchor(0x7FFF_FFFF_1234, new(-1920, 10.5, 800, 600));
        Brief brief = new("Heart", "show flow", "grade 9", ["valves", "blood"], ["turn"]);
        ScriptCommand[] commands =
        [
            new Say("यह केंद्रक है \"quoted\"\nline"),
            C,
            new Circle(new(1.25, -2), 3, 4, null, null),
            new Box(new(1, 2, 3, 4), false, "a", "b"),
            new Box(new(1, 2, 3, 4), true, null, null),
            new Underline(new(1, 2), new(3, 4), "word"),
            new Polyline(PolylineKind.Arrow, [new(1, 2), new(3, 4)], false, "a"),
            new Polyline(PolylineKind.Line, [new(1, 2), new(3, 4)], false, null),
            new Polyline(PolylineKind.Path, [new(1, 2), new(3, 4), new(5, 6)], true, null),
            new WrittenText("F = ma", new(5, 6)),
            new PointedLabel("केंद्रक", new(5, 6), new(7, 8)),
            new PointedLabel("Nucleus", new(5, 6), null),
            new OpenBoard(),
            new OfferBoard(),
            new Change("b3", new BoardText(BoardTextKind.Note, "छोटा")),
            new Prefer("short notes"),
            new BoardText(BoardTextKind.Heading, "h"),
            new BoardText(BoardTextKind.Note, "n"),
            new BoardText(BoardTextKind.Fact, "f"),
            new Definition("Osmosis", "Water moving"),
            new Formula("E=mc^2", "Energy"),
            new Formula("\\frac{a}{b}", null),
            new Table(["a", "b"], [["1", "2"], ["3", ""]]),
            new Steps(["one", "two"]),
            new Sketch(400, 300, [C, new WrittenText("t", new(1, 2))]),
            new Picture("plant cell", "A leaf cell"),
            new Generate(GenerateKind.Model3D, brief),
            new Generate(GenerateKind.Model2D, brief),
            new Generate(GenerateKind.Simulation, brief with { Interactions = [] }),
            new Question("q1", QuestionType.Choice, "Which?", ["a", "b"], "a", "think"),
            new Question("q2", QuestionType.Recall, "What?", [], "a", "think"),
            new Feedback("q1", false, "No"),
            new QuizResult(3, 5, ["osmosis"]),
        ];
        foreach (var (command, i) in commands.Select((c, i) => (c, i)))
        {
            s.Add(answer, command, i % 2 == 0 ? anchor : null);
        }

        return s;
    }

    /// <summary>All fields as text, made without the code under test.</summary>
    private static string Describe(SceneItem item) => $"{item.AnswerId} {item.Anchor} {Describe(item.Command)}";

    internal static string Describe(ScriptCommand command) => command switch
    {
        Sketch sketch => $"Sketch {sketch.Width}x{sketch.Height}: {string.Join("; ", sketch.Commands.Select(Describe))}",
        Change change => $"Change {change.Block}: {Describe(change.To)}",
        _ => command.GetType().Name + JsonSerializer.Serialize(command, command.GetType()),
    };
}
