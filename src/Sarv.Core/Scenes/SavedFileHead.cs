using System.IO.Compression;
using System.Text.Json;

namespace Sarv.Core.Scenes;

/// <summary>
/// The first lines of a saved file's description, which say what a list needs to know. What follows them is neither
/// unpacked nor looked at.
/// </summary>
internal static class SavedFileHead
{
    /// <summary>Far more than a title and two dates need, and nothing beside a picture of the screen.</summary>
    private const int Most = 1 << 16;

    /// <param name="end">The property that ends it. Those before it are in the document.</param>
    /// <exception cref="JsonException">It is not written as we write it.</exception>
    public static JsonDocument Read(ZipArchive zip, string name, string end)
    {
        using var entry = (zip.GetEntry(name) ?? throw new InvalidDataException($"This saved file has no {name}.")).Open();
        var bytes = new byte[Most];
        var read = bytes.AsSpan(0, entry.ReadAtLeast(bytes, Most, throwOnEndOfStream: false));
        var json = new Utf8JsonReader(read, isFinalBlock: false, default);
        while (json.Read())
        {
            if (json.TokenType == JsonTokenType.PropertyName && json.CurrentDepth == 1 && json.ValueTextEquals(end))
            {
                var before = read[..(int)json.TokenStartIndex].TrimEnd(" \t\r\n,"u8);
                return JsonDocument.Parse((byte[])[.. before, (byte)'}']);
            }
        }

        throw new JsonException($"There is no \"{end}\" at the beginning.");
    }
}
