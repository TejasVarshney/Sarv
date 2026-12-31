using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Tests.Script;

public class ScriptParserTests
{
    [Fact]
    public void A_line_split_across_chunks_arrives_once_whole()
    {
        var p = new ScriptParser();
        Assert.Empty(p.Feed("{\"circle\":[510,3"));
        var c = Assert.IsType<Circle>(Assert.Single(p.Feed("50,90,90],\"label\":\"Nucleus\"}\n")));
        Assert.Equal((new Pt(510, 350), "Nucleus"), (c.Center, c.Label));
    }

    [Fact]
    public void One_bad_line_does_not_stop_the_answer()
    {
        var p = new ScriptParser();
        Assert.Equal(2, p.Feed("{\"say\":\"a\"}\n{\"circle\":[1,2}\n{\"say\":\"b\"}\n").Count);
        Assert.Single(p.Skipped);
    }

    [Fact]
    public void Code_fences_and_prose_are_passed_over() =>
        Assert.IsType<Say>(Assert.Single(Parse("Here you go:\n```json\n{\"say\":\"hi\"}\n```\n")));

    [Theory]
    [InlineData("{\"circle\":[1,2,-3,4]}")]
    [InlineData("{\"arrow\":[[1,2]]}")]
    [InlineData("{\"clear\":true}")]
    [InlineData("{\"box\":[1,2,3]}")]
    [InlineData("{\"box\":[1,2,\"3\",4]}")]
    [InlineData("{\"circle\":[1,2,3,1e999]}")]
    [InlineData("{\"say\":\"\"}")]
    [InlineData("{\"say\":5}")]
    [InlineData("{\"text\":\"no place\"}")]
    [InlineData("{\"board\":\"clear\"}")]
    [InlineData("{\"table\":{\"columns\":[\"a\",\"b\"],\"rows\":[[\"1\"]]}}")]
    [InlineData("{\"question\":{\"id\":\"q\",\"type\":\"essay\",\"text\":\"t\",\"answer\":\"a\",\"hint\":\"h\"}}")]
    [InlineData("{\"question\":{\"id\":\"q\",\"type\":\"choice\",\"text\":\"t\",\"answer\":\"a\",\"hint\":\"h\"}}")]
    [InlineData("{}")]
    [InlineData("[1,2]")]
    public void Impossible_or_unknown_commands_are_skipped(string line)
    {
        var p = new ScriptParser();
        Assert.Empty(p.Feed(line + "\n"));
        Assert.Equal(line, Assert.Single(p.Skipped).Text);
        Assert.NotEmpty(p.Skipped[0].Reason);
    }

    /// <summary>Half an emoji, as an escape and as a raw character, alone and inside a sketch.</summary>
    [Theory]
    [InlineData("{\"say\":\"a \\ud83d b\"}")]
    [InlineData("{\"say\":\"a RAW b\"}")]
    [InlineData("{\"\\ud83d\":1}")]
    [InlineData("{\"definition\":{\"term\":\"\\ud83d\",\"meaning\":\"m\"}}")]
    public void A_broken_character_does_not_stop_the_answer(string line)
    {
        var p = new ScriptParser();
        Assert.Equal(new Say("next"), Assert.Single(p.Feed(line.Replace("RAW", "\ud83d", StringComparison.Ordinal) + "\n{\"say\":\"next\"}\n")));
        Assert.Single(p.Skipped);
    }

    [Fact]
    public void Empty_or_null_extras_do_not_lose_the_shape()
    {
        Assert.Equal(new Circle(new(1, 2), 3, 4, null, null), One("{\"circle\":[1,2,3,4],\"label\":\"\",\"target\":\" \"}"));
        Assert.Equal(new PointedLabel("a", new(1, 2), null), One("{\"label\":\"a\",\"at\":[1,2],\"to\":null}"));
    }

    [Fact]
    public void Two_commands_on_one_line_are_both_read()
    {
        var p = new ScriptParser();
        Assert.Equal(
            [new Say("Here"), new Circle(new(1, 2), 3, 4, "Nucleus", null)],
            p.Feed("{\"say\":\"Here\",\"circle\":[1,2,3,4],\"label\":\"Nucleus\"}\n"));
        Assert.Empty(p.Skipped);
    }

    [Theory]
    [InlineData("{\"say\":\"a } b\"} {\"circle\":[1,2,3,4]}")]
    [InlineData("[{\"say\":\"a } b\"},{\"circle\":[1,2,3,4]}]")]
    [InlineData("The set {1,2}: {\"say\":\"a } b\"}{\"circle\":[1,2,3,4]}")]
    public void Whole_commands_one_after_another_on_a_line_are_all_read(string line) =>
        Assert.Equal([new Say("a } b"), new Circle(new(1, 2), 3, 4, null, null)], Parse(line));

    [Fact]
    public void A_label_shared_by_two_shapes_is_written_once() => Assert.Equal(
        [new Circle(new(1, 2), 3, 4, "Nucleus", null), new Box(new(5, 6, 7, 8), false, null, null)],
        new ScriptParser().Feed("{\"circle\":[1,2,3,4],\"box\":[5,6,7,8],\"label\":\"Nucleus\"}\n"));

    [Fact]
    public void A_bad_command_does_not_take_a_good_one_on_its_line_with_it()
    {
        var p = new ScriptParser();
        Assert.IsType<Circle>(Assert.Single(p.Feed("{\"text\":\"Nucleus\",\"circle\":[1,2,3,4]}\n")));
        Assert.Contains("at", Assert.Single(p.Skipped).Reason);
    }

    [Theory]
    [InlineData("{\"say\":\"hi\"},")]
    [InlineData("[{\"say\":\"hi\"},")]
    [InlineData("{\"say\":\"hi\"}]")]
    [InlineData("```json {\"say\":\"hi\"}")]
    [InlineData("Here you go: {\"say\":\"hi\"}")]
    [InlineData("{\"say\":\"hi\"} That is all.")]
    public void Things_around_a_command_do_not_lose_it(string line) => Assert.Equal(new Say("hi"), One(line));

    [Fact]
    public void Hindi_text_is_kept() =>
        Assert.Equal("यह केंद्रक है", ((Say)Parse("{\"say\":\"यह केंद्रक है\"}")[0]).Text);

    [Fact]
    public void A_label_on_a_shape_is_not_a_separate_label() =>
        Assert.IsType<Circle>(Assert.Single(Parse("{\"label\":\"x\",\"circle\":[1,2,3,4]}")));

    [Fact]
    public void A_sketch_cannot_open_the_board() =>
        Assert.Empty(((Sketch)Parse("{\"sketch\":{\"size\":[10,10],\"commands\":[{\"board\":\"open\"}]}}")[0]).Commands);

    [Fact]
    public void Windows_line_ends_and_empty_lines_are_fine() =>
        Assert.Equal(2, Parse("{\"say\":\"a\"}\r\n\r\n{\"say\":\"b\"}\r\n").Count);

    // One test per row of the format table.

    [Fact]
    public void Say_is_read() => Assert.Equal(new Say("hi"), One("{\"say\":\"hi\"}"));

    [Fact]
    public void Circle_is_read() => Assert.Equal(
        new Circle(new(10, 20), 30, 40, "Nucleus", "Save button"),
        One("{\"circle\":[10,20,30,40],\"label\":\"Nucleus\",\"target\":\"Save button\"}"));

    [Fact]
    public void Box_and_highlight_are_read()
    {
        Assert.Equal(new Box(new(1, 2, 3, 4), false, "a", "b"), One("{\"box\":[1,2,3,4],\"label\":\"a\",\"target\":\"b\"}"));
        Assert.Equal(new Box(new(1, 2, 3, 4), true, null, null), One("{\"highlight\":[1,2,3,4]}"));
    }

    [Fact]
    public void Underline_is_read() =>
        Assert.Equal(new Underline(new(1, 2), new(3, 4), "word"), One("{\"underline\":[1,2,3,4],\"target\":\"word\"}"));

    [Theory]
    [InlineData("arrow", PolylineKind.Arrow)]
    [InlineData("line", PolylineKind.Line)]
    [InlineData("path", PolylineKind.Path)]
    public void Arrow_line_and_path_are_read(string key, PolylineKind kind)
    {
        var p = Assert.IsType<Polyline>(One($"{{\"{key}\":[[1,2],[3,4.5]],\"label\":\"a\"}}"));
        Assert.Equal((kind, false, "a"), (p.Kind, p.Closed, p.Label));
        Assert.Equal([new(1, 2), new(3, 4.5)], p.Points);
    }

    [Fact]
    public void A_path_can_be_closed() => Assert.True(((Polyline)One("{\"path\":[[1,2],[3,4],[5,6]],\"closed\":true}")).Closed);

    [Fact]
    public void Text_is_read() => Assert.Equal(new WrittenText("F = ma", new(5, 6)), One("{\"text\":\"F = ma\",\"at\":[5,6]}"));

    [Fact]
    public void Label_is_read()
    {
        Assert.Equal(new PointedLabel("Nucleus", new(5, 6), new(7, 8)), One("{\"label\":\"Nucleus\",\"at\":[5,6],\"to\":[7,8]}"));
        Assert.Equal(new PointedLabel("Nucleus", new(5, 6), null), One("{\"label\":\"Nucleus\",\"at\":[5,6]}"));
    }

    [Fact]
    public void Board_is_read() => Assert.Equal(new OpenBoard(), One("{\"board\":\"open\"}"));

    [Fact]
    public void Offer_is_read() => Assert.Equal(new OfferBoard(), One("""{"board":"offer"}"""));

    [Fact]
    public void Change_holds_a_board_command() => Assert.Equal(
        new Change("b3", new BoardText(BoardTextKind.Note, "Short")), One("""{"change":"b3","to":{"note":"Short"}}"""));

    [Theory]
    [InlineData("""{"change":"b3","to":{"say":"x"}}""")]
    [InlineData("""{"change":"b3","to":{"circle":[1,2,3,4]}}""")]
    [InlineData("""{"change":"b3","to":{"board":"open"}}""")]
    [InlineData("""{"change":"b3","to":{"change":"b4","to":{"note":"x"}}}""")]
    [InlineData("""{"change":"b3","to":{"note":"x","fact":"y"}}""")]
    [InlineData("""{"change":"","to":{"note":"x"}}""")]
    [InlineData("""{"change":"b3","to":"x"}""")]
    [InlineData("""{"change":"b3"}""")]
    public void Bad_change_is_skipped(string line)
    {
        var p = new ScriptParser();
        Assert.Empty(p.Feed(line + "\n"));
        Assert.Equal(line, Assert.Single(p.Skipped).Text);
    }

    [Fact]
    public void A_change_to_something_unreadable_says_what_was_wrong_with_it()
    {
        var p = new ScriptParser();
        Assert.Empty(p.Feed("""{"change":"b3","to":{"steps":[]}}""" + "\n"));
        Assert.Contains(p.Skipped, s => s.Reason.Contains("steps", StringComparison.Ordinal));
    }

    [Fact]
    public void Prefer_is_read() => Assert.Equal(new Prefer("short notes"), One("""{"prefer":"short notes"}"""));

    [Theory]
    [InlineData("heading", BoardTextKind.Heading)]
    [InlineData("note", BoardTextKind.Note)]
    [InlineData("fact", BoardTextKind.Fact)]
    public void Heading_note_and_fact_are_read(string key, BoardTextKind kind) =>
        Assert.Equal(new BoardText(kind, "Cells"), One($"{{\"{key}\":\"Cells\"}}"));

    [Fact]
    public void Definition_is_read() =>
        Assert.Equal(new Definition("Osmosis", "Water moving"), One("{\"definition\":{\"term\":\"Osmosis\",\"meaning\":\"Water moving\"}}"));

    [Fact]
    public void Formula_is_read()
    {
        Assert.Equal(new Formula("E=mc^2", "Energy"), One("{\"formula\":{\"latex\":\"E=mc^2\",\"note\":\"Energy\"}}"));
        Assert.Equal(new Formula("E=mc^2", null), One("{\"formula\":{\"latex\":\"E=mc^2\"}}"));
    }

    [Fact]
    public void Table_is_read()
    {
        var t = Assert.IsType<Table>(One("{\"table\":{\"columns\":[\"a\",\"b\"],\"rows\":[[\"1\",\"2\"],[\"3\",\"4\"]]}}"));
        Assert.Equal(["a", "b"], t.Columns);
        Assert.Equal([["1", "2"], ["3", "4"]], t.Rows);
    }

    [Fact]
    public void Steps_are_read() => Assert.Equal(["one", "two"], Assert.IsType<Steps>(One("{\"steps\":[\"one\",\"two\"]}")).Items);

    [Fact]
    public void Sketch_is_read_and_a_bad_command_inside_does_not_spoil_it()
    {
        var p = new ScriptParser();
        var s = Assert.IsType<Sketch>(Assert.Single(p.Feed(
            "{\"sketch\":{\"size\":[400,300],\"commands\":[{\"circle\":[1,2,3,4]},{\"circle\":[1]},{\"say\":\"no\"},{\"text\":\"t\",\"at\":[1,2]}]}}\n")));
        Assert.Equal((400, 300), (s.Width, s.Height));
        Assert.Equal([new Circle(new(1, 2), 3, 4, null, null), new WrittenText("t", new(1, 2))], s.Commands);
        Assert.Equal(2, p.Skipped.Count);
    }

    [Fact]
    public void Picture_is_read() =>
        Assert.Equal(new Picture("plant cell", "A leaf cell"), One("{\"picture\":{\"search\":\"plant cell\",\"caption\":\"A leaf cell\"}}"));

    [Theory]
    [InlineData("model3d", GenerateKind.Model3D)]
    [InlineData("model2d", GenerateKind.Model2D)]
    [InlineData("simulation", GenerateKind.Simulation)]
    public void Models_and_simulations_are_read(string key, GenerateKind kind)
    {
        var g = Assert.IsType<Generate>(One(
            $"{{\"{key}\":{{\"title\":\"Heart\",\"purpose\":\"show flow\",\"level\":\"grade 9\",\"must_include\":[\"valves\"],\"interactions\":[\"turn\",\"open\"]}}}}"));
        Assert.Equal((kind, "Heart", "show flow", "grade 9"), (g.Kind, g.Brief.Title, g.Brief.Purpose, g.Brief.Level));
        Assert.Equal(["valves"], g.Brief.MustInclude);
        Assert.Equal(["turn", "open"], g.Brief.Interactions);
    }

    [Theory]
    [InlineData("choice", QuestionType.Choice)]
    [InlineData("short", QuestionType.Short)]
    [InlineData("diagram", QuestionType.Diagram)]
    [InlineData("recall", QuestionType.Recall)]
    public void Question_is_read(string key, QuestionType type)
    {
        var q = Assert.IsType<Question>(One(
            $"{{\"question\":{{\"id\":\"q1\",\"type\":\"{key}\",\"text\":\"Which?\",\"options\":[\"a\",\"b\"],\"answer\":\"a\",\"hint\":\"think\"}}}}"));
        Assert.Equal(("q1", type, "Which?", "a", "think"), (q.Id, q.Type, q.Text, q.Answer, q.Hint));
        Assert.Equal(["a", "b"], q.Options);
    }

    [Fact]
    public void A_question_without_options_has_none() =>
        Assert.Empty(((Question)One("{\"question\":{\"id\":\"q\",\"type\":\"short\",\"text\":\"t\",\"answer\":\"a\",\"hint\":\"h\"}}")).Options);

    [Fact]
    public void Feedback_is_read() =>
        Assert.Equal(new Feedback("q1", true, "Yes"), One("{\"feedback\":{\"id\":\"q1\",\"correct\":true,\"text\":\"Yes\"}}"));

    [Fact]
    public void Result_is_read()
    {
        var r = Assert.IsType<QuizResult>(One("{\"result\":{\"score\":3,\"total\":5,\"weak\":[\"osmosis\"]}}"));
        Assert.Equal((3, 5), (r.Score, r.Total));
        Assert.Equal(["osmosis"], r.WeakTopics);
    }

    private static IReadOnlyList<ScriptCommand> Parse(string s)
    {
        var p = new ScriptParser();
        return [.. p.Feed(s), .. p.Complete()];
    }

    private static ScriptCommand One(string line) => Assert.Single(Parse(line));
}
