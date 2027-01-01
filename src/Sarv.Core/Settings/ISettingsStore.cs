namespace Sarv.Core.Settings;

/// <summary>Any thread may use it.</summary>
public interface ISettingsStore
{
    SarvSettings Current { get; }

    /// <summary>Raised after a save, on the thread that saved.</summary>
    event Action<SarvSettings>? Changed;

    /// <exception cref="IOException">They could not be written. <see cref="Current"/> is as before.</exception>
    void Save(SarvSettings settings);

    /// <summary>
    /// Saves them with this change. Whoever changes one setting uses this, or a change that another thread makes at the same
    /// moment would be lost. Stand-ins need not take care of that.
    /// </summary>
    /// <exception cref="IOException">As with <see cref="Save"/>.</exception>
    void Change(Func<SarvSettings, SarvSettings> change) => Save(change(Current));
}

/// <summary>Keeps keys for APIs where Windows keeps passwords. Never write one to a file or a log.</summary>
public interface ISecretStore
{
    bool Has(string name);

    string? Read(string name);

    void Write(string name, string secret);

    void Delete(string name);
}
