using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Sarv.Core.Settings;

/// <summary>
/// Keeps the settings in one readable file. A setting that cannot be read gets its default and does not spoil the
/// others. A file that cannot be read at all is kept beside the new one, with .old added to its name.
/// </summary>
public sealed class SettingsFile : ISettingsStore
{
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };

    private readonly object _gate = new();
    private readonly string _path;
    private SarvSettings _current;

    public SettingsFile(string path) => (_path, _current) = (path, Load(path));

    public event Action<SarvSettings>? Changed;

    public SarvSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void Save(SarvSettings settings)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            var unfinished = _path + ".new";
            try
            {
                File.WriteAllText(unfinished, JsonSerializer.Serialize(settings, Format));
                File.Move(unfinished, _path, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                File.Delete(unfinished);
                throw e as IOException ?? new IOException($"The settings could not be saved. {e.Message}", e);
            }

            _current = settings;
        }

        Changed?.Invoke(settings);
    }

    private static SarvSettings Load(string path)
    {
        if (!File.Exists(path))
        {
            return new();
        }

        try
        {
            return Read(JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new JsonException("These are not settings."));
        }
        catch (Exception e) when (e is JsonException or ArgumentException) // the second is for a name that comes twice
        {
            File.Move(path, path + ".old", overwrite: true);
            return new();
        }
    }

    private static SarvSettings Read(JsonObject saved)
    {
        var settings = new SarvSettings();
        foreach (var (name, value) in saved)
        {
            // One at a time, so that a value from another version costs only its own setting.
            var all = JsonSerializer.SerializeToNode(settings, Format)!.AsObject();
            if (!all.ContainsKey(name))
            {
                continue;
            }

            all[name] = value?.DeepClone();
            try
            {
                settings = all.Deserialize<SarvSettings>(Format)!;
            }
            catch (JsonException)
            {
                // The default stays.
            }
        }

        return settings;
    }
}
