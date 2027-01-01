using System.IO.Compression;
using System.Text.Json;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;

namespace Sarv.Core.Boards;

/// <summary>What a list needs to know of a board.</summary>
public sealed record BoardHead(Guid Id, string Title, DateTimeOffset Made);

/// <summary>Reads and writes .sarvboard files: a zip with board.json and one PNG per picture.</summary>
public static class BoardFile
{
    public const string Extension = ".sarvboard";

    private const int Version = 1;
    private const string Description = "board.json";

    /// <summary>Older files do not have it, and in those nobody gave one.</summary>
    private const string GivenTitle = "titleGiven";

    /// <summary>Only a pen that can tell has it, and older files never do.</summary>
    private const string Pressures = "pressures";

    public static void Write(Stream to, BoardState board)
    {
        using var zip = new ZipArchive(to, ZipArchiveMode.Create, leaveOpen: true);
        using (var description = zip.CreateEntry(Description).Open())
        using (var json = new Utf8JsonWriter(description, ScriptWriter.Readable))
        {
            json.WriteStartObject();
            json.WriteNumber("version", Version);
            json.WriteString("id", board.Id);
            json.WriteString("title", board.Title);
            if (board.IsTitleGiven)
            {
                json.WriteBoolean(GivenTitle, true);
            }

            json.WriteString("made", board.Made);
            ScriptWriter.Numbers(json, "page", board.Page.Width, board.Page.Height);
            json.WriteStartArray("blocks");
            foreach (var block in board.Blocks)
            {
                WriteBlock(json, block);
            }

            json.WriteEndArray();
            WriteStrokes(json, board.Strokes);
            json.WriteStartArray("talk");
            foreach (var line in board.Talk)
            {
                json.WriteStartObject();
                json.WriteString("by", NameOf(line.IsStudent ? Writer.Student : Writer.Teacher));
                json.WriteString("text", line.Text);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        foreach (var block in board.Blocks)
        {
            if (block.Picture is { } found)
            {
                // A PNG is compressed already.
                using var picture = zip.CreateEntry(PictureName(block.Id), CompressionLevel.NoCompression).Open();
                picture.Write(found.Png);
            }
        }
    }

    /// <summary>Opens a board, leaving out blocks whose content cannot be read.</summary>
    /// <exception cref="NotSupportedException">The file was made by another version.</exception>
    /// <exception cref="InvalidDataException">The file is damaged, or not one of ours.</exception>
    public static BoardState Read(Stream from) => Read(from, out _);

    /// <inheritdoc cref="Read(Stream)"/>
    /// <param name="skipped">What was left out, and why.</param>
    public static BoardState Read(Stream from, out IReadOnlyList<SkippedLine> skipped)
    {
        var leftOut = new List<SkippedLine>();
        skipped = leftOut;
        try
        {
            using var zip = new ZipArchive(from, ZipArchiveMode.Read, leaveOpen: true);
            using var description = JsonDocument.Parse(SavedDrawingFile.Bytes(zip, Description));
            var root = description.RootElement;
            CheckVersion(root);
            var blocks = root.GetProperty("blocks").EnumerateArray().Select(b => ReadBlock(zip, b, leftOut)).OfType<BoardBlock>().ToList();
            if (ReadPoint(root.GetProperty("page")) is not { X: > 0, Y: > 0 } page || blocks.DistinctBy(b => b.Id).Count() != blocks.Count)
            {
                throw new FormatException("The board is not described as expected.");
            }

            return new(
                root.GetProperty("id").GetGuid(), Text(root, "title"), root.GetProperty("made").GetDateTimeOffset(), new(page.X, page.Y),
                blocks, ReadStrokes(root),
                [.. root.GetProperty("talk").EnumerateArray().Select(l => new TalkLine(ReadWriter(l) == Writer.Student, Text(l, "text")))])
            {
                IsTitleGiven = root.TryGetProperty(GivenTitle, out var given) && given.GetBoolean(),
            };
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("This saved board is damaged.", e);
        }
    }

    /// <summary>Only the beginning, so that a long list of boards is there at once.</summary>
    /// <exception cref="NotSupportedException">The file was made by another version.</exception>
    /// <exception cref="InvalidDataException">The file is damaged, or not one of ours.</exception>
    public static BoardHead ReadHead(Stream from)
    {
        try
        {
            using var zip = new ZipArchive(from, ZipArchiveMode.Read, leaveOpen: true);
            using var head = SavedFileHead.Read(zip, Description, "page");
            var root = head.RootElement;
            CheckVersion(root);
            return new(root.GetProperty("id").GetGuid(), Text(root, "title"), root.GetProperty("made").GetDateTimeOffset());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("This saved board is damaged.", e);
        }
    }

    private static void CheckVersion(JsonElement root)
    {
        var version = root.GetProperty("version").GetInt32();
        if (version != Version)
        {
            throw new NotSupportedException($"This board was saved in format {version}; this app reads format {Version}.");
        }
    }

    private static string PictureName(string block) => $"picture-{block}.png";

    private static string NameOf(Writer writer) => writer == Writer.Student ? "student" : "teacher";

    private static void WriteBlock(Utf8JsonWriter json, BoardBlock block)
    {
        json.WriteStartObject();
        json.WriteString("id", block.Id);
        json.WriteString("answer", block.Answer);
        json.WriteString("by", NameOf(block.By));
        json.WritePropertyName("content");
        ScriptWriter.Write(json, block.Content);
        if (block.PinnedAt is { } at)
        {
            ScriptWriter.Numbers(json, "pin", at.X, at.Y);
        }

        if (block.Picture is { } picture)
        {
            json.WriteStartObject("picture");
            ScriptWriter.Numbers(json, "size", picture.Width, picture.Height);
            json.WriteString("credit", picture.Credit);
            if (picture.Source is { } source)
            {
                json.WriteString("source", source);
            }

            json.WriteEndObject();
        }

        WriteStrokes(json, block.Strokes);
        json.WriteEndObject();
    }

    private static void WriteStrokes(Utf8JsonWriter json, IReadOnlyList<PenStroke> strokes)
    {
        json.WriteStartArray("strokes");
        foreach (var stroke in strokes)
        {
            json.WriteStartObject();
            json.WriteString("colour", stroke.Colour);
            json.WriteNumber("width", stroke.Width);
            ScriptWriter.Numbers(json, "points", [.. stroke.Points.SelectMany(p => new[] { p.X, p.Y })]);
            if (stroke.Pressures is { } pressures)
            {
                ScriptWriter.Numbers(json, Pressures, [.. pressures]);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    /// <summary>Null when its content cannot be read.</summary>
    private static BoardBlock? ReadBlock(ZipArchive zip, JsonElement block, List<SkippedLine> skipped)
    {
        // Only names we give, so that a made-up file cannot point anywhere else.
        var id = Text(block, "id");
        if (Blackboard.Number(id) == 0)
        {
            throw new FormatException("A block has a name that we do not give.");
        }

        var parser = new ScriptParser();
        var commands = parser.ReadCommands(block.GetProperty("content"));
        skipped.AddRange(parser.Skipped);
        if (commands is not [var content] || !Blackboard.IsBlock(content))
        {
            if (parser.Skipped.Count == 0)
            {
                skipped.Add(new(block.GetProperty("content").GetRawText(), "not one block of a board"));
            }

            return null;
        }

        return new(id, block.GetProperty("answer").GetGuid(), ReadWriter(block), content)
        {
            PinnedAt = block.TryGetProperty("pin", out var at) ? ReadPoint(at) : null,
            Picture = block.TryGetProperty("picture", out var picture) ? ReadPicture(zip, id, picture) : null,
            Strokes = ReadStrokes(block),
        };
    }

    private static PictureData ReadPicture(ZipArchive zip, string id, JsonElement picture) =>
        picture.GetProperty("size").EnumerateArray().Select(n => n.GetInt32()).ToArray() is [> 0 and var width, > 0 and var height]
            ? new(
                SavedDrawingFile.Bytes(zip, PictureName(id)), width, height, Text(picture, "credit"),
                picture.TryGetProperty("source", out _) ? Text(picture, "source") : null)
            : throw new FormatException("A picture needs a size.");

    private static List<PenStroke> ReadStrokes(JsonElement from) => [.. from.GetProperty("strokes").EnumerateArray().Select(ReadStroke)];

    private static PenStroke ReadStroke(JsonElement stroke)
    {
        var points = ReadPoints(stroke.GetProperty("points"));
        var pressures = stroke.TryGetProperty(Pressures, out var all) ? all.EnumerateArray().Select(Finite).ToList() : null;
        return pressures is null || pressures.Count == points.Count
            ? new(points, Text(stroke, "colour"), Finite(stroke.GetProperty("width"))) { Pressures = pressures }
            : throw new FormatException("Every point needs a pressure, or none.");
    }

    private static Pt ReadPoint(JsonElement numbers) =>
        ReadPoints(numbers) is [var point] ? point : throw new FormatException("A place needs two numbers.");

    /// <summary>A stroke has many points, so they are one list: x, y, x, y.</summary>
    private static List<Pt> ReadPoints(JsonElement numbers)
    {
        var all = numbers.EnumerateArray().Select(Finite).ToList();
        return all.Count % 2 == 0
            ? [.. all.Chunk(2).Select(p => new Pt(p[0], p[1]))]
            : throw new FormatException("Every point needs two numbers.");
    }

    private static double Finite(JsonElement number) =>
        number.GetDouble() is var n && double.IsFinite(n) ? n : throw new FormatException("A number is too large.");

    private static Writer ReadWriter(JsonElement from) => Text(from, "by") switch
    {
        "teacher" => Writer.Teacher,
        "student" => Writer.Student,
        var other => throw new FormatException($"\"{other}\" does not write on boards."),
    };

    private static string Text(JsonElement from, string key) =>
        from.GetProperty(key).GetString() ?? throw new FormatException($"\"{key}\" is empty.");
}
