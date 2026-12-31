namespace Sarv.Core.Settings;

/// <summary>Any thread may use it.</summary>
public interface ISettingsStore
{
    SarvSettings Current { get; }

    /// <summary>Raised after a save, on the thread that saved.</summary>
    event Action<SarvSettings>? Changed;

    /// <exception cref="IOException">They could not be written. <see cref="Current"/> is as before.</exception>
    void Save(SarvSettings settings);
}

/// <summary>Keeps keys for APIs where Windows keeps passwords. Never write one to a file or a log.</summary>
public interface ISecretStore
{
    bool Has(string name);

    string? Read(string name);

    void Write(string name, string secret);

    void Delete(string name);
}
