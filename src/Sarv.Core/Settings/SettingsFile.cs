using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Sarv.Core.Settings;

/// <summary>
/// Keeps the settings in one readable file. A setting that cannot be read gets its default and does not spoil the
/// others. A file with anything in it that could not be used is also kept as it was, with .old added to its name.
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

    /// <exception cref="IOException">
    /// There are settings, but another program holds the file. They are not taken for lost: saving would overwrite them.
    /// </exception>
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

    public void Save(SarvSettings settings) => Change(_ => settings);

    public void Change(Func<SarvSettings, SarvSettings> change)
    {
        SarvSettings settings;
        lock (_gate)
        {
            settings = change(_current);
            var unfinished = _path + ".new";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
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

        var text = WhenFree(() => File.ReadAllText(path));
        SarvSettings settings;
        bool isAllUsed;
        try
        {
            settings = Read(JsonNode.Parse(text) as JsonObject ?? throw new JsonException("These are not settings."), out isAllUsed);
        }
        catch (Exception e) when (e is JsonException or ArgumentException) // the second is for a name that comes twice
        {
            (settings, isAllUsed) = (new(), false);
        }

        if (!isAllUsed)
        {
            WhenFree(() =>
            {
                File.Copy(path, path + ".old", overwrite: true);
                return true;
            });
        }

        return settings;
    }

    /// <summary>Virus scanners and backups hold a file for a moment.</summary>
    private static T WhenFree<T>(Func<T> use)
    {
        for (var tries = 0; ; tries++)
        {
            try
            {
                return use();
            }
            catch (IOException) when (tries < 10)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static SarvSettings Read(JsonObject saved, out bool isAllUsed)
    {
        var settings = new SarvSettings();
        isAllUsed = true;
        foreach (var (name, value) in saved)
        {
            // One at a time, so that a value from another version costs only its own setting.
            var all = JsonSerializer.SerializeToNode(settings, Format)!.AsObject();
            if (!all.ContainsKey(name))
            {
                isAllUsed = false;
                continue;
            }

            all[name] = value?.DeepClone();
            try
            {
                settings = all.Deserialize<SarvSettings>(Format)!;
            }
            catch (JsonException)
            {
                isAllUsed = false; // the default stays
            }
        }

        return settings;
    }
}
