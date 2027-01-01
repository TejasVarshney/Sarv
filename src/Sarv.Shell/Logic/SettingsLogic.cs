using System.Text.RegularExpressions;
using Sarv.Core.Boards;
using Sarv.Core.Scenes;
using Sarv.Core.Settings;

namespace Sarv.Shell.Logic;

/// <param name="Private">The app's own folder: settings, log, speech models.</param>
/// <param name="Saved">Where the student's saved drawings go. They may keep other things there.</param>
internal sealed record SarvFolders(string Private, string Saved)
{
    public static SarvFolders Real { get; } = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sarv"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sarv"));

    /// <summary>Not for checks, which have folders of their own: those must leave Windows' settings and the student's keys alone.</summary>
    public bool AreReal => this == Real;

    /// <summary>What the names of keys begin with in Windows' password store.</summary>
    public string SecretPrefix => AreReal ? "Sarv/" : $"Sarv check/{Private}/";

    public string Settings => Path.Combine(Private, "settings.json");

    /// <summary>Where the boards save themselves. Nothing else of ours is there.</summary>
    public string Boards => Path.Combine(Saved, "Boards");

    /// <summary>The files that turn speech into text.</summary>
    public string Models => Path.Combine(Private, "models");

    public string Log => Path.Combine(Private, "log.txt");

    /// <summary>How far the first start came.</summary>
    public string FirstStart => Path.Combine(Private, "first-start.txt");
}

/// <summary>Everything the settings window does. Each change counts at once; there is no Save button.</summary>
internal sealed partial class SettingsLogic(ISettingsStore store, ISecretStore secrets, IAiChecks checks, SarvFolders folders)
{
    public SarvSettings Settings => store.Current;

    public SarvFolders Folders => folders;

    /// <summary>The AIs this student may use, best first.</summary>
    public IReadOnlyList<AiOffer> Offers => OffersFor(store.Current.Age);

    public AiOffer? Chosen => Offers.FirstOrDefault(o => o.ConnectionId == store.Current.Quick.ConnectionId);

    /// <summary>The one for the blackboard. Null when it is the same as <see cref="Chosen"/>.</summary>
    public AiOffer? ChosenForBoard => Offers.FirstOrDefault(o => o.ConnectionId == store.Current.Deep?.ConnectionId);

    /// <summary>Whether a key is stored for the address of now. The key itself is never shown again, so there is no way to get it here.</summary>
    public bool HasKey => KeyName is { } name && secrets.Has(name);

    /// <summary>The one whose address is chosen. The last one stands for any other address.</summary>
    public ApiProvider Provider => ApiAccess.Providers.FirstOrDefault(p => p.Address == Settings.ApiAddress) ?? ApiAccess.Providers[^1];

    /// <summary>Null when the address is none.</summary>
    private string? KeyName => ApiAccess.Address(Settings.ApiAddress) is { } address ? ApiAccess.SecretName(address) : null;

    public string WhatIsSent
    {
        get
        {
            var quick = Chosen?.Name ?? Texts.Get(Text.YourAi);
            return Texts.Get(Text.WhatIsSent, quick, ChosenForBoard?.Name ?? quick)
                + (Chosen?.ConnectionId == ConnectionIds.ClaudeCode || ChosenForBoard?.ConnectionId == ConnectionIds.ClaudeCode ? " " + Texts.Get(Text.ClaudeCodeAdds) : "");
        }
    }

    /// <summary>With the boards and what was exported of them, which go with them.</summary>
    public int SavedDrawings
    {
        get
        {
            try
            {
                return SavedFiles().Count(f => Path.GetExtension(f) == SavedDrawingFile.Extension) + BoardFiles().Count + Exports().Count;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    /// <returns>Null when it was saved, or what to tell the student.</returns>
    public string? Change(Func<SarvSettings, SarvSettings> change)
    {
        try
        {
            store.Change(change);
            return null;
        }
        catch (IOException e)
        {
            return Texts.Get(Text.NotSaved, e.Message);
        }
    }

    public string? SetAge(AgeBand age) => Change(s =>
    {
        var offers = OffersFor(age);
        var stays = offers.Count == 0 || offers.Any(o => o.ConnectionId == s.Quick.ConnectionId);

        // Without one of its own, the board has that of the screen, which is allowed then.
        var deep = offers.Count == 0 || offers.Any(o => o.ConnectionId == s.Deep?.ConnectionId) ? s.Deep : null;
        return s with { Age = age, Quick = stays ? s.Quick : new(offers[0].ConnectionId, offers[0].Normal), Deep = deep };
    });

    public string? ChooseAi(string connection) => Offers.FirstOrDefault(o => o.ConnectionId == connection) is { } offer
        ? Change(s => s with { Quick = new(offer.ConnectionId, offer.Normal) })
        : null;

    public string? ChooseModel(string model) => Change(s => s with { Quick = s.Quick with { Model = model } });

    /// <param name="connection">Null for the same as <see cref="ChooseAi"/>, whatever that is.</param>
    public string? ChooseDeep(string? connection) => connection is null
        ? Change(s => s with { Deep = null })
        : Offers.FirstOrDefault(o => o.ConnectionId == connection) is { } offer ? Change(s => s with { Deep = new(offer.ConnectionId, offer.Normal) }) : null;

    /// <summary>Only when the board has an AI of its own.</summary>
    public string? ChooseDeepModel(string model) => Change(s => s with { Deep = s.Deep is { } deep ? deep with { Model = model } : null });

    public string? RemovePreference(string preference) => Change(s => s with { Preferences = [.. s.Preferences.Where(p => p != preference)] });

    /// <summary>Each provider has other models, so that has to be chosen anew. The key of an address the student typed goes with it.</summary>
    /// <returns>Null when it was saved, or what to tell the student.</returns>
    public string? ChooseAddress(string typed)
    {
        if (ApiAccess.Address(typed) is not { } address)
        {
            return Texts.Get(Text.AddressIsNone);
        }

        var clean = address.ToString().TrimEnd('/');
        if (clean == Settings.ApiAddress)
        {
            return null;
        }

        var problem = Provider.Address is null && HasKey ? RemoveKey() : null;
        return problem ?? Change(s => s with { ApiAddress = clean, Quick = WithoutModel(s.Quick)!, Deep = WithoutModel(s.Deep) });

        static AiChoice? WithoutModel(AiChoice? choice) => choice?.ConnectionId == ConnectionIds.Api ? choice with { Model = "" } : choice;
    }

    /// <returns>Null when it is stored, or what to tell the student.</returns>
    public string? SaveKey(string key)
    {
        // Pasted keys often bring a line end along.
        var clean = key.Trim();
        return clean.Length == 0 || KeyName is not { } name ? null : WithKeys(() => secrets.Write(name, clean), Text.KeyNotSaved);
    }

    /// <returns>Null when it is gone, or what to tell the student.</returns>
    public string? RemoveKey() => KeyName is { } name ? WithKeys(() => secrets.Delete(name), Text.KeyNotRemoved) : null;

    /// <summary>Removes what Sarv has stored on this PC. After that it starts as on the first day.</summary>
    /// <param name="savedDrawingsToo">Only drawings and boards that Sarv saved or exported; anything else in those folders stays.</param>
    /// <returns>What is still there: files another program holds, or the key.</returns>
    public IReadOnlyList<string> DeleteEverything(bool savedDrawingsToo)
    {
        var left = new List<string>();
        var keys = ApiAccess.Providers.Select(p => p.Address).OfType<string>().Select(a => ApiAccess.SecretName(new(a))).Append(KeyName).OfType<string>().Distinct();
        if (WithKeys(() => keys.ToList().ForEach(secrets.Delete), Text.KeyNotRemoved) is not null)
        {
            left.Add(Texts.Get(Text.KeyBox));
        }

        // First forget what is in memory: that writes a new file, which then goes with the others.
        if (Change(_ => new()) is not null)
        {
            left.Add(folders.Settings);
        }

        foreach (var file in Listed(folders.Private, () => FilesIn(folders.Private))
            .Concat(Listed(folders.Saved, UnfinishedFiles)).Concat(Listed(folders.Boards, UnfinishedBoards)).Concat(Listed(folders.Saved, UnfinishedExports))
            .Concat(savedDrawingsToo ? Listed(folders.Saved, SavedFiles).Concat(Listed(folders.Boards, BoardFiles)).Concat(Listed(folders.Saved, () => Exports(left))) : []))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                left.Add(file);
            }
        }

        // Windows may not let us look into a folder. That must not end this halfway, nor look as if all went well.
        List<string> Listed(string folder, Func<List<string>> list)
        {
            try
            {
                return list();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                left.Add(folder);
                return [];
            }
        }

        foreach (var folder in Directory.Exists(folders.Private) ? Directory.GetDirectories(folders.Private) : [])
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Something in it is held, and that is in the list already; an empty folder says nothing about the student.
            }
        }

        if (savedDrawingsToo && Directory.Exists(folders.Boards))
        {
            try
            {
                // Only when nothing is left in it.
                Directory.Delete(folders.Boards);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The student keeps something there, or what is held is in the list already.
            }
        }

        return [.. left.Distinct()];
    }

    /// <summary>The fault itself is not passed on, not even to the log: its message could have the key in it.</summary>
    private static string? WithKeys(Action act, Text otherwise)
    {
        try
        {
            act();
            return null;
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.TraceWarning($"Windows' password store refused: {e.GetType().FullName}");
            return Texts.Get(otherwise);
        }
    }

    private static List<string> FilesIn(string folder) =>
        Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order()] : [];

    private IReadOnlyList<AiOffer> OffersFor(AgeBand age) =>
        [.. AgeRules.Allowed(age).Select(id => checks.Offers.FirstOrDefault(o => o.ConnectionId == id)).OfType<AiOffer>()];

    /// <summary>Left when the PC went off while a drawing was being saved. The student has never seen them.</summary>
    private List<string> UnfinishedFiles() => Directory.Exists(folders.Saved)
        ? [.. Directory.GetFiles(folders.Saved, "*.part").Where(f => Unfinished().IsMatch(Path.GetFileName(f)))]
        : [];

    private List<string> UnfinishedExports() =>
        Directory.Exists(folders.Saved) ? [.. Directory.GetFiles(folders.Saved, "*" + ExportMark.Unfinished)] : [];

    /// <summary>Exported boards, by the mark inside: the student may have given them other names, and keep other pictures beside them.</summary>
    /// <param name="held">Gets those that cannot be read now, so nobody knows whose they are.</param>
    private List<string> Exports(List<string>? held = null)
    {
        return Directory.Exists(folders.Saved) ? [.. Directory.EnumerateFiles(folders.Saved).Where(IsOurs)] : [];

        bool IsOurs(string file)
        {
            try
            {
                return Path.GetExtension(file).ToLowerInvariant() is ".png" or ".pdf" && ExportMark.IsIn(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                held?.Add(file);
                return false;
            }
        }
    }

    private List<string> UnfinishedBoards() => BoardsFolder("*" + BoardFile.Extension + ".part");

    private List<string> BoardFiles() => BoardsFolder("*" + BoardFile.Extension);

    private List<string> BoardsFolder(string names) => Directory.Exists(folders.Boards) ? [.. Directory.GetFiles(folders.Boards, names)] : [];

    /// <summary>As <see cref="Saving"/> names them.</summary>
    [GeneratedRegex(@"^\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d( \(\d+\))?(-\d+)?\.(png|sarv)\.part$")]
    private static partial Regex Unfinished();

    /// <summary>Each saved drawing, and the pictures that were saved with it under the same name.</summary>
    private List<string> SavedFiles()
    {
        if (!Directory.Exists(folders.Saved))
        {
            return [];
        }

        var drawings = Directory.GetFiles(folders.Saved, "*" + SavedDrawingFile.Extension);
        var names = drawings.Select(d => Path.GetFileNameWithoutExtension(d)!).ToArray();
        var pictures = Directory.GetFiles(folders.Saved, "*.png").Where(p => names.Any(n => IsPictureOf(Path.GetFileNameWithoutExtension(p), n)));
        return [.. drawings, .. pictures];

        // "today.png", or "today-2.png" for the second page.
        static bool IsPictureOf(string picture, string drawing) =>
            picture == drawing || (picture.StartsWith(drawing + "-", StringComparison.Ordinal) && picture[(drawing.Length + 1)..].All(char.IsAsciiDigit));
    }
}
