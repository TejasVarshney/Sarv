using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Sarv.Core.Geometry;

namespace Sarv.Core.Script;

/// <summary>Writes commands in the format <see cref="ScriptParser"/> reads.</summary>
public static class ScriptWriter
{
    // Hindi and other scripts stay readable. What is written is never placed inside a web page.
    internal static readonly JsonWriterOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The command as one line of an answer, without a line end.</summary>
    public static string Line(ScriptCommand command)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, Readable))
        {
            Write(json, command);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    internal static void Write(Utf8JsonWriter json, ScriptCommand command)
    {
        json.WriteStartObject();
        switch (command)
        {
            case Say c:
                json.WriteString("say", c.Text);
                break;
            case Circle c:
                Numbers(json, "circle", c.Center.X, c.Center.Y, c.Rx, c.Ry);
                Optional(json, "label", c.Label);
                Optional(json, "target", c.Target);
                break;
            case Box c:
                Numbers(json, c.Filled ? "highlight" : "box", c.Rect.X, c.Rect.Y, c.Rect.Width, c.Rect.Height);
                Optional(json, "label", c.Label);
                Optional(json, "target", c.Target);
                break;
            case Underline c:
                Numbers(json, "underline", c.From.X, c.From.Y, c.To.X, c.To.Y);
                Optional(json, "target", c.Target);
                break;
            case Polyline c:
                json.WriteStartArray(c.Kind switch { PolylineKind.Arrow => "arrow", PolylineKind.Line => "line", _ => "path" });
                foreach (var point in c.Points)
                {
                    Point(json, point);
                }

                json.WriteEndArray();
                if (c.Closed)
                {
                    json.WriteBoolean("closed", true);
                }

                Optional(json, "label", c.Label);
                break;
            case WrittenText c:
                json.WriteString("text", c.Text);
                Point(json, "at", c.At);
                break;
            case PointedLabel c:
                json.WriteString("label", c.Text);
                Point(json, "at", c.At);
                if (c.To is { } to)
                {
                    Point(json, "to", to);
                }

                break;
            case OpenBoard:
                json.WriteString("board", "open");
                break;
            case OfferBoard:
                json.WriteString("board", "offer");
                break;
            case Change c:
                json.WriteString("change", c.Block);
                json.WritePropertyName("to");
                Write(json, c.To);
                break;
            case Prefer c:
                json.WriteString("prefer", c.Text);
                break;
            case BoardText c:
                json.WriteString(c.Kind switch { BoardTextKind.Heading => "heading", BoardTextKind.Note => "note", _ => "fact" }, c.Text);
                break;
            case Definition c:
                json.WriteStartObject("definition");
                json.WriteString("term", c.Term);
                json.WriteString("meaning", c.Meaning);
                json.WriteEndObject();
                break;
            case Formula c:
                json.WriteStartObject("formula");
                json.WriteString("latex", c.Latex);
                Optional(json, "note", c.Note);
                json.WriteEndObject();
                break;
            case Table c:
                json.WriteStartObject("table");
                Texts(json, "columns", c.Columns);
                json.WriteStartArray("rows");
                foreach (var row in c.Rows)
                {
                    Texts(json, row);
                }

                json.WriteEndArray();
                json.WriteEndObject();
                break;
            case Steps c:
                Texts(json, "steps", c.Items);
                break;
            case Sketch c:
                json.WriteStartObject("sketch");
                Numbers(json, "size", c.Width, c.Height);
                json.WriteStartArray("commands");
                foreach (var inner in c.Commands)
                {
                    Write(json, inner);
                }

                json.WriteEndArray();
                json.WriteEndObject();
                break;
            case Picture c:
                json.WriteStartObject("picture");
                json.WriteString("search", c.Search);
                json.WriteString("caption", c.Caption);
                json.WriteEndObject();
                break;
            case Generate c:
                json.WriteStartObject(c.Kind switch { GenerateKind.Model3D => "model3d", GenerateKind.Model2D => "model2d", _ => "simulation" });
                json.WriteString("title", c.Brief.Title);
                json.WriteString("purpose", c.Brief.Purpose);
                json.WriteString("level", c.Brief.Level);
                Texts(json, "must_include", c.Brief.MustInclude);
                Texts(json, "interactions", c.Brief.Interactions);
                json.WriteEndObject();
                break;
            case Question c:
                json.WriteStartObject("question");
                json.WriteString("id", c.Id);
                json.WriteString("type", c.Type.ToString().ToLowerInvariant());
                json.WriteString("text", c.Text);
                Texts(json, "options", c.Options);
                json.WriteString("answer", c.Answer);
                json.WriteString("hint", c.Hint);
                json.WriteEndObject();
                break;
            case Feedback c:
                json.WriteStartObject("feedback");
                json.WriteString("id", c.Id);
                json.WriteBoolean("correct", c.Correct);
                json.WriteString("text", c.Text);
                json.WriteEndObject();
                break;
            case QuizResult c:
                json.WriteStartObject("result");
                json.WriteNumber("score", c.Score);
                json.WriteNumber("total", c.Total);
                Texts(json, "weak", c.WeakTopics);
                json.WriteEndObject();
                break;
            default:
                throw new NotSupportedException($"{command.GetType().Name} cannot be written.");
        }

        json.WriteEndObject();
    }

    internal static void Numbers(Utf8JsonWriter json, string key, params ReadOnlySpan<double> numbers)
    {
        json.WriteStartArray(key);
        foreach (var number in numbers)
        {
            json.WriteNumberValue(number);
        }

        json.WriteEndArray();
    }

    private static void Point(Utf8JsonWriter json, string key, Pt point) => Numbers(json, key, point.X, point.Y);

    private static void Point(Utf8JsonWriter json, Pt point)
    {
        json.WriteStartArray();
        json.WriteNumberValue(point.X);
        json.WriteNumberValue(point.Y);
        json.WriteEndArray();
    }

    private static void Texts(Utf8JsonWriter json, string key, IReadOnlyList<string> texts)
    {
        json.WritePropertyName(key);
        Texts(json, texts);
    }

    private static void Texts(Utf8JsonWriter json, IReadOnlyList<string> texts)
    {
        json.WriteStartArray();
        foreach (var text in texts)
        {
            json.WriteStringValue(text);
        }

        json.WriteEndArray();
    }

    private static void Optional(Utf8JsonWriter json, string key, string? text)
    {
        if (text is not null)
        {
            json.WriteString(key, text);
        }
    }
}
