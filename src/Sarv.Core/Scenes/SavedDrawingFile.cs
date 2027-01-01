using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using Sarv.Core.Script;

namespace Sarv.Core.Scenes;

/// <summary>Reads and writes .sarv files: a zip with drawing.json and one PNG per page.</summary>
public static class SavedDrawingFile
{
    public const string Extension = ".sarv";

    private const int Version = 1;
    private const string Description = "drawing.json";

    // Hindi and other scripts stay readable in the file. It is never placed inside a web page.
    private static readonly JsonWriterOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static void Write(Stream to, SavedDrawing drawing)
    {
        using var zip = new ZipArchive(to, ZipArchiveMode.Create, leaveOpen: true);
        using (var description = zip.CreateEntry(Description).Open())
        using (var json = new Utf8JsonWriter(description, Readable))
        {
            json.WriteStartObject();
            json.WriteNumber("version", Version);
            json.WriteString("saved", drawing.SavedAt);
            json.WriteStartArray("pages");
            for (var i = 0; i < drawing.Pages.Count; i++)
            {
                var page = drawing.Pages[i];
                json.WriteStartObject();
                json.WriteString("picture", PictureName(i));
                ScriptWriter.Numbers(json, "size", page.Width, page.Height);
                json.WriteStartArray("commands");
                foreach (var command in page.Commands)
                {
                    ScriptWriter.Write(json, command);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        for (var i = 0; i < drawing.Pages.Count; i++)
        {
            // A PNG is compressed already.
            using var picture = zip.CreateEntry(PictureName(i), CompressionLevel.NoCompression).Open();
            picture.Write(drawing.Pages[i].Png);
        }
    }

    /// <exception cref="NotSupportedException">The file was made by another version.</exception>
    /// <exception cref="InvalidDataException">The file is damaged, or not one of ours.</exception>
    public static SavedDrawing Read(Stream from)
    {
        try
        {
            using var zip = new ZipArchive(from, ZipArchiveMode.Read, leaveOpen: true);
            using var description = JsonDocument.Parse(Bytes(zip, Description));
            var root = description.RootElement;
            CheckVersion(root);
            var parser = new ScriptParser();
            return new(
                root.GetProperty("saved").GetDateTimeOffset(),
                [.. root.GetProperty("pages").EnumerateArray().Select((page, i) => ReadPage(zip, page, i, parser))]);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("This saved drawing is damaged.", e);
        }
    }

    /// <summary>When it was saved, without reading its pictures.</summary>
    /// <inheritdoc cref="Read"/>
    public static DateTimeOffset ReadSavedAt(Stream from)
    {
        try
        {
            using var zip = new ZipArchive(from, ZipArchiveMode.Read, leaveOpen: true);
            using var head = SavedFileHead.Read(zip, Description, "pages");
            CheckVersion(head.RootElement);
            return head.RootElement.GetProperty("saved").GetDateTimeOffset();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("This saved drawing is damaged.", e);
        }
    }

    private static void CheckVersion(JsonElement root)
    {
        var version = root.GetProperty("version").GetInt32();
        if (version != Version)
        {
            throw new NotSupportedException($"This drawing was saved in format {version}; this app reads format {Version}.");
        }
    }

    private static string PictureName(int page) => $"page-{page + 1}.png";

    private static SavedPage ReadPage(ZipArchive zip, JsonElement page, int index, ScriptParser parser)
    {
        // The name is only ever the one we give, so a made-up file cannot point anywhere else.
        if (page.GetProperty("picture").GetString() != PictureName(index)
            || page.GetProperty("size").EnumerateArray().Select(n => n.GetInt32()).ToArray() is not [> 0 and var width, > 0 and var height])
        {
            throw new FormatException("A page is not described as expected.");
        }

        return new(
            Bytes(zip, PictureName(index)), width, height,
            [.. page.GetProperty("commands").EnumerateArray().SelectMany(parser.ReadCommands)]);
    }

    internal static byte[] Bytes(ZipArchive zip, string name)
    {
        using var entry = (zip.GetEntry(name) ?? throw new InvalidDataException($"This saved file has no {name}.")).Open();
        using var bytes = new MemoryStream();
        entry.CopyTo(bytes);
        return bytes.ToArray();
    }
}
