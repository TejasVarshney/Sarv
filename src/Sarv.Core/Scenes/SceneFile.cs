using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Scenes;

/// <summary>Saves and opens scenes. Each drawing is kept as the same command an AI would send.</summary>
public static class SceneFile
{
    private const int Version = 1;

    // Hindi and other scripts stay readable in the file. It is never placed inside a web page.
    private static readonly JsonWriterOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Write(Scene s)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, Readable))
        {
            json.WriteStartObject();
            json.WriteNumber("version", Version);
            json.WriteStartArray("items");
            foreach (var item in s.Items)
            {
                json.WriteStartObject();
                json.WriteString("id", item.Id);
                json.WriteString("answer", item.AnswerId);
                if (item.Anchor is { } anchor)
                {
                    var (x, y, width, height) = anchor.WindowAtDrawing;
                    json.WriteStartObject("anchor");
                    json.WriteNumber("window", anchor.WindowId);
                    ScriptWriter.Numbers(json, "at", x, y, width, height);
                    json.WriteEndObject();
                }

                json.WritePropertyName("command");
                ScriptWriter.Write(json, item.Command);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Opens a scene, leaving out drawings that cannot be read.</summary>
    /// <exception cref="NotSupportedException">The file was made by another version.</exception>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    public static Scene Read(string json) => Read(json, out _);

    /// <inheritdoc cref="Read(string)"/>
    /// <param name="skipped">The drawings left out, and why.</param>
    public static Scene Read(string json, out IReadOnlyList<SkippedLine> skipped)
    {
        var parser = new ScriptParser();
        skipped = parser.Skipped;
        try
        {
            using var document = JsonDocument.Parse(json);
            var version = document.RootElement.GetProperty("version").GetInt32();
            if (version != Version)
            {
                throw new NotSupportedException($"This drawing was saved in format {version}; this app reads format {Version}.");
            }

            return Scene.Of(document.RootElement.GetProperty("items").EnumerateArray().Select(i => ReadItem(i, parser)).OfType<SceneItem>().ToList());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("This saved drawing is damaged.", e);
        }
    }

    private static SceneItem? ReadItem(JsonElement item, ScriptParser parser)
    {
        Anchor? anchor = null;
        if (item.TryGetProperty("anchor", out var saved))
        {
            var at = saved.GetProperty("at").EnumerateArray().Select(n => n.GetDouble()).ToArray();
            anchor = at.Length == 4
                ? new(saved.GetProperty("window").GetInt64(), new(at[0], at[1], at[2], at[3]))
                : throw new FormatException("A window needs four numbers.");
        }

        var (id, answer) = (item.GetProperty("id").GetGuid(), item.GetProperty("answer").GetGuid());
        return parser.ReadCommands(item.GetProperty("command")) is [var command, ..] ? new(id, answer, command, anchor) : null;
    }
}
