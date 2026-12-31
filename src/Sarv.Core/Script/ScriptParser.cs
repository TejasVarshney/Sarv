using System.Text;
using System.Text.Json;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;

namespace Sarv.Core.Script;

/// <summary>A line that was passed over, and why, for the log.</summary>
public sealed record SkippedLine(string Text, string Reason);

/// <summary>
/// Reads an answer as it arrives, in pieces of any size, and gives each command as soon as its line is complete.
/// Lines that cannot be read are skipped and never stop the answer.
/// </summary>
public sealed class ScriptParser
{
    // A line has at least one of these; "label" counts only when there is no other.
    private static readonly Dictionary<string, Func<JsonElement, ScriptParser, ScriptCommand>> Readers = new()
    {
        ["say"] = (line, _) => new Say(Text(line, "say")),
        ["circle"] = (line, _) => ReadCircle(line),
        ["box"] = (line, _) => ReadBox(line, "box", filled: false),
        ["highlight"] = (line, _) => ReadBox(line, "highlight", filled: true),
        ["underline"] = (line, _) => ReadUnderline(line),
        ["arrow"] = (line, _) => ReadPolyline(line, "arrow", PolylineKind.Arrow),
        ["line"] = (line, _) => ReadPolyline(line, "line", PolylineKind.Line),
        ["path"] = (line, _) => ReadPolyline(line, "path", PolylineKind.Path),
        ["text"] = (line, _) => new WrittenText(Text(line, "text"), Point(Get(line, "at"), "at")),
        ["board"] = (line, _) => Text(line, "board") switch
        {
            "open" => new OpenBoard(),
            "offer" => new OfferBoard(),
            _ => throw new BadLine("\"board\" can only be \"open\" or \"offer\""),
        },
        ["change"] = (line, parser) => parser.ReadChange(line),
        ["prefer"] = (line, _) => new Prefer(Text(line, "prefer")),
        ["heading"] = (line, _) => new BoardText(BoardTextKind.Heading, Text(line, "heading")),
        ["note"] = (line, _) => new BoardText(BoardTextKind.Note, Text(line, "note")),
        ["fact"] = (line, _) => new BoardText(BoardTextKind.Fact, Text(line, "fact")),
        ["definition"] = (line, _) => ReadDefinition(Object(line, "definition")),
        ["formula"] = (line, _) => ReadFormula(Object(line, "formula")),
        ["table"] = (line, _) => ReadTable(Object(line, "table")),
        ["steps"] = (line, _) => new Steps(Texts(line, "steps", atLeast: 1)),
        ["sketch"] = (line, parser) => parser.ReadSketch(Object(line, "sketch")),
        ["picture"] = (line, _) => ReadPicture(Object(line, "picture")),
        ["model3d"] = (line, _) => new Generate(GenerateKind.Model3D, ReadBrief(Object(line, "model3d"))),
        ["model2d"] = (line, _) => new Generate(GenerateKind.Model2D, ReadBrief(Object(line, "model2d"))),
        ["simulation"] = (line, _) => new Generate(GenerateKind.Simulation, ReadBrief(Object(line, "simulation"))),
        ["question"] = (line, _) => ReadQuestion(Object(line, "question")),
        ["feedback"] = (line, _) => ReadFeedback(Object(line, "feedback")),
        ["result"] = (line, _) => ReadResult(Object(line, "result")),
    };

    private readonly StringBuilder _unfinished = new();
    private readonly List<SkippedLine> _skipped = [];

    /// <summary>Everything passed over so far, except empty lines and code fences.</summary>
    public IReadOnlyList<SkippedLine> Skipped => _skipped;

    /// <summary>Takes the next piece of the answer and returns the commands it completed.</summary>
    public IReadOnlyList<ScriptCommand> Feed(string chunk)
    {
        var commands = new List<ScriptCommand>();
        var start = 0;
        for (var end = chunk.IndexOf('\n'); end >= 0; end = chunk.IndexOf('\n', start))
        {
            _unfinished.Append(chunk, start, end - start);
            ReadUnfinished(commands);
            start = end + 1;
        }

        _unfinished.Append(chunk, start, chunk.Length - start);
        return commands;
    }

    /// <summary>Call when the answer has ended: returns the last line if it had no line end.</summary>
    public IReadOnlyList<ScriptCommand> Complete()
    {
        var commands = new List<ScriptCommand>();
        ReadUnfinished(commands);
        return commands;
    }

    private void ReadUnfinished(List<ScriptCommand> commands)
    {
        var line = _unfinished.ToString().Trim();
        _unfinished.Clear();
        if (line.Length == 0 || (line.StartsWith("```", StringComparison.Ordinal) && !line.Contains('{')))
        {
            return;
        }

        // An AI may put a list bracket, a comma, a fence, a few words or another command around a command.
        var objects = Objects(line);
        if (objects.Count == 0)
        {
            _skipped.Add(new(line, "not a whole command"));
        }

        foreach (var json in objects)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                commands.AddRange(ReadCommands(document.RootElement));
            }
            catch (Exception e) when (e is JsonException or ArgumentException)
            {
                // An ArgumentException means half a character, such as part of an emoji.
                _skipped.Add(new(json, $"not valid JSON: {e.Message}"));
            }
        }
    }

    /// <summary>The parts of a line from each opening brace to the one that closes it, leaving out braces in texts.</summary>
    private static List<string> Objects(string line)
    {
        var objects = new List<string>();
        int depth = 0, from = 0;
        var inText = false;
        for (var i = 0; i < line.Length; i++)
        {
            switch (line[i])
            {
                case '\\' when inText:
                    i++;
                    break;
                case '"' when depth > 0:
                    inText = !inText;
                    break;
                case '{' when !inText:
                    from = depth++ == 0 ? i : from;
                    break;
                case '}' when !inText && depth > 0 && --depth == 0:
                    objects.Add(line[from..(i + 1)]);
                    break;
            }
        }

        return objects;
    }

    /// <summary>Reads the commands of one line, usually one, and records why any was skipped.</summary>
    internal List<ScriptCommand> ReadCommands(JsonElement line)
    {
        var commands = new List<ScriptCommand>();
        var readers = new List<Func<JsonElement, ScriptParser, ScriptCommand>>();
        try
        {
            if (line.ValueKind == JsonValueKind.Object)
            {
                readers.AddRange(line.EnumerateObject().Select(p => Readers.GetValueOrDefault(p.Name)).OfType<Func<JsonElement, ScriptParser, ScriptCommand>>());
                if (readers.Count == 0 && line.TryGetProperty("label", out _))
                {
                    readers.Add((l, _) => ReadLabel(l));
                }
            }

            if (readers.Count == 0)
            {
                throw new BadLine("not a known command");
            }
        }
        catch (Exception e) when (e is BadLine or InvalidOperationException)
        {
            Skip(e);
        }

        foreach (var read in readers)
        {
            try
            {
                commands.Add(read(line, this));
            }
            catch (Exception e) when (e is BadLine or InvalidOperationException)
            {
                Skip(e);
            }
        }

        // An InvalidOperationException means half a character, such as part of an emoji.
        void Skip(Exception why) => _skipped.Add(new(line.GetRawText(), why.Message));

        // A label belongs to the first shape on the line.
        var labelled = false;
        for (var i = 0; i < commands.Count; i++)
        {
            var command = commands[i];
            commands[i] = !labelled ? command : command switch
            {
                Circle c => c with { Label = null },
                Box b => b with { Label = null },
                Polyline p => p with { Label = null },
                _ => command,
            };
            labelled |= command is Circle or Box or Polyline;
        }

        return commands;
    }

    private static PointedLabel ReadLabel(JsonElement line) => new(
        Text(line, "label"), Point(Get(line, "at"), "at"),
        line.TryGetProperty("to", out var to) && to.ValueKind != JsonValueKind.Null ? Point(to, "to") : null);

    private static Circle ReadCircle(JsonElement line)
    {
        var n = Numbers(line, "circle", 4);
        return n[2] > 0 && n[3] > 0
            ? new(new(n[0], n[1]), n[2], n[3], OptionalText(line, "label"), OptionalText(line, "target"))
            : throw new BadLine("a circle needs a size above zero");
    }

    private static Box ReadBox(JsonElement line, string key, bool filled)
    {
        var n = Numbers(line, key, 4);
        return n[2] > 0 && n[3] > 0
            ? new(new(n[0], n[1], n[2], n[3]), filled, OptionalText(line, "label"), OptionalText(line, "target"))
            : throw new BadLine($"a {key} needs a size above zero");
    }

    private static Underline ReadUnderline(JsonElement line)
    {
        var n = Numbers(line, "underline", 4);
        return new(new(n[0], n[1]), new(n[2], n[3]), OptionalText(line, "target"));
    }

    private static Polyline ReadPolyline(JsonElement line, string key, PolylineKind kind)
    {
        var points = Array(line, key).Select(p => Point(p, key)).ToList();
        if (points.Count < 2)
        {
            throw new BadLine($"\"{key}\" needs at least two points");
        }

        var closed = line.TryGetProperty("closed", out var c) && c.ValueKind == JsonValueKind.True;
        return new(kind, points, closed, OptionalText(line, "label"));
    }

    private static Definition ReadDefinition(JsonElement o) => new(Text(o, "term"), Text(o, "meaning"));

    private static Formula ReadFormula(JsonElement o) => new(Text(o, "latex"), OptionalText(o, "note"));

    private static Table ReadTable(JsonElement o)
    {
        var columns = Texts(o, "columns", atLeast: 1);
        var rows = Array(o, "rows").Select(row => Strings(row, "rows")).ToList();
        return rows.All(r => r.Count == columns.Count)
            ? new(columns, rows)
            : throw new BadLine("every row of a table needs one value per column");
    }

    private Sketch ReadSketch(JsonElement o)
    {
        var size = Numbers(o, "size", 2);
        if (size[0] <= 0 || size[1] <= 0)
        {
            throw new BadLine("a sketch needs a size above zero");
        }

        var commands = new List<ScriptCommand>();
        foreach (var inner in Array(o, "commands"))
        {
            foreach (var command in ReadCommands(inner))
            {
                if (command is Circle or Box or Underline or Polyline or WrittenText or PointedLabel)
                {
                    commands.Add(command);
                }
                else
                {
                    _skipped.Add(new(inner.GetRawText(), "a sketch can hold only screen drawings"));
                }
            }
        }

        return new(size[0], size[1], commands);
    }

    private Change ReadChange(JsonElement line)
    {
        var block = Text(line, "change");
        return ReadCommands(Object(line, "to")) is [var to] && Blackboard.IsBlock(to)
            ? new(block, to)
            : throw new BadLine("\"to\" must be one block of the board");
    }

    private static Picture ReadPicture(JsonElement o) => new(Text(o, "search"), Text(o, "caption"));

    private static Brief ReadBrief(JsonElement o) => new(
        Text(o, "title"), Text(o, "purpose"), Text(o, "level"), Texts(o, "must_include", atLeast: 1),
        o.TryGetProperty("interactions", out _) ? Texts(o, "interactions", atLeast: 0) : []);

    private static Question ReadQuestion(JsonElement o)
    {
        var type = Text(o, "type") switch
        {
            "choice" => QuestionType.Choice,
            "short" => QuestionType.Short,
            "diagram" => QuestionType.Diagram,
            "recall" => QuestionType.Recall,
            var other => throw new BadLine($"unknown question type \"{other}\""),
        };
        var options = o.TryGetProperty("options", out _) ? Texts(o, "options", atLeast: 0) : [];
        return type != QuestionType.Choice || options.Count >= 2
            ? new(Text(o, "id"), type, Text(o, "text"), options, Text(o, "answer"), Text(o, "hint"))
            : throw new BadLine("a choice question needs at least two options");
    }

    private static Feedback ReadFeedback(JsonElement o)
    {
        var correct = Get(o, "correct");
        return correct.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? new(Text(o, "id"), correct.GetBoolean(), Text(o, "text"))
            : throw new BadLine("\"correct\" must be true or false");
    }

    private static QuizResult ReadResult(JsonElement o)
    {
        var (score, total) = (WholeNumber(o, "score"), WholeNumber(o, "total"));
        if (score > total)
        {
            throw new BadLine("\"score\" cannot be higher than \"total\"");
        }

        return new(score, total, o.TryGetProperty("weak", out _) ? Texts(o, "weak", atLeast: 0) : []);
    }

    private static JsonElement Get(JsonElement o, string key) =>
        o.TryGetProperty(key, out var value) ? value : throw new BadLine($"\"{key}\" is missing");

    private static JsonElement Object(JsonElement o, string key) =>
        Get(o, key) is { ValueKind: JsonValueKind.Object } value ? value : throw new BadLine($"\"{key}\" must be an object");

    private static JsonElement.ArrayEnumerator Array(JsonElement o, string key) =>
        Get(o, key) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : throw new BadLine($"\"{key}\" must be a list");

    private static string Text(JsonElement o, string key) =>
        OptionalText(o, key) ?? throw new BadLine($"\"{key}\" is missing or empty");

    private static string? OptionalText(JsonElement o, string key) =>
        !o.TryGetProperty(key, out var value) || value.ValueKind == JsonValueKind.Null ? null
        : value.ValueKind != JsonValueKind.String ? throw new BadLine($"\"{key}\" must be text")
        : string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString();

    private static List<string> Texts(JsonElement o, string key, int atLeast)
    {
        var texts = Strings(Get(o, key), key);
        return texts.Count >= atLeast ? texts : throw new BadLine($"\"{key}\" must not be empty");
    }

    private static List<string> Strings(JsonElement list, string key) =>
        list.ValueKind == JsonValueKind.Array && list.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String)
            ? list.EnumerateArray().Select(e => e.GetString()!).ToList()
            : throw new BadLine($"\"{key}\" must be a list of texts");

    private static double[] Numbers(JsonElement o, string key, int count) => ToNumbers(Get(o, key), key, count);

    private static double[] ToNumbers(JsonElement list, string key, int count)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() != count)
        {
            throw new BadLine($"\"{key}\" needs {count} numbers");
        }

        return list.EnumerateArray().Select(e =>
            e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var n) && double.IsFinite(n)
                ? n
                : throw new BadLine($"\"{key}\" needs {count} numbers")).ToArray();
    }

    private static int WholeNumber(JsonElement o, string key) =>
        Get(o, key) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var n) && n >= 0
            ? n
            : throw new BadLine($"\"{key}\" must be a whole number, 0 or more");

    private static Pt Point(JsonElement list, string key)
    {
        var n = ToNumbers(list, key, 2);
        return new(n[0], n[1]);
    }

    private sealed class BadLine(string reason) : Exception(reason);
}
