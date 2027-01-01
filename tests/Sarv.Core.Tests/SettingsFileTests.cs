using Sarv.Core.Listening;
using Sarv.Core.Settings;

namespace Sarv.Core.Tests.Settings;

public sealed class SettingsFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sarv-settings").FullName;

    private string File => Path.Combine(_folder, "deeper", "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Settings_come_back_as_they_were_saved()
    {
        var changed = new SarvSettings
        {
            Age = AgeBand.From13To17,
            Level = Level.PhD,
            Language = AnswerLanguage.Hindi,
            Quick = new(ConnectionIds.Codex, "some-model"),
            Deep = new(ConnectionIds.ClaudeCode, "deep-model"),
            Preferences = ["short notes", "उदाहरण क्रिकेट से"],
            ApiAddress = "https://api.example.com/v1",
            LightBoard = true,
            Pictures = false,
            DrawingsFollow = true,
            MicrophoneId = "mic",
            SpeechModel = SpeechModel.Fast,
            Speaking = new("en", "हिन्दी", 1.25),
            Muted = true,
            Captions = false,
            Shortcut = TalkShortcut.CtrlWin,
            PenColour = "#00FF00",
            StartWithWindows = true,
        };
        foreach (var property in typeof(SarvSettings).GetProperties())
        {
            Assert.False(Equals(property.GetValue(new SarvSettings()), property.GetValue(changed)), $"The test does not change {property.Name}.");
        }

        var store = new SettingsFile(File);
        SarvSettings? told = null;
        store.Changed += s => told = s;
        store.Save(changed);

        Assert.Equal(changed, store.Current);
        Assert.Equal(changed, told);
        Assert.Equal(changed, new SettingsFile(File).Current);
    }

    [Fact]
    public void Preferences_are_compared_by_what_they_say()
    {
        var list = new List<string> { "short notes", "more sketches" };
        var (one, other) = (new SarvSettings { Preferences = list }, new SarvSettings { Preferences = ["short notes", "more sketches"] });
        Assert.Equal(one, other);
        Assert.Equal(one.GetHashCode(), other.GetHashCode());
        Assert.NotEqual(one, one with { Preferences = ["more sketches", "short notes"] });

        // Settings never change after they were made.
        list.Add("longer notes");
        Assert.Equal(one, other);
    }

    /// <summary>They go into what the AI is told, one on each line.</summary>
    [Fact]
    public void Preferences_are_few_short_lines()
    {
        var settings = new SarvSettings { Preferences = [.. Enumerable.Range(1, 11).Select(i => $"wish {i}"), " ", new string('a', 199) + "😀", " two\nlines "] };
        Assert.Equal(10, settings.Preferences.Count);
        Assert.Equal(["wish 4", "two lines"], [settings.Preferences[0], settings.Preferences[^1]]);
        Assert.Equal(new string('a', 199), settings.Preferences[^2]);
        new SettingsFile(File).Save(settings);
        Assert.Equal(settings, new SettingsFile(File).Current);
    }

    /// <summary>It keeps its place, so that the same wish said again changes nothing, and starts no new conversation.</summary>
    [Fact]
    public void The_same_preference_is_there_once() =>
        Assert.Equal(["short notes", "more sketches"], new SarvSettings { Preferences = ["short notes", "more sketches", " Short notes "] }.Preferences);

    [Fact]
    public void Changes_from_two_threads_are_both_kept()
    {
        ISettingsStore store = new SettingsFile(File);
        Parallel.Invoke(
            () =>
            {
                for (var i = 1; i <= 40; i++)
                {
                    store.Change(s => s with { ApiAddress = $"{i}" });
                }
            },
            () =>
            {
                for (var i = 1; i <= 40; i++)
                {
                    store.Change(s => s with { PenColour = $"{s.PenColour.Length}" + s.PenColour });
                }
            });
        Assert.Equal("40", store.Current.ApiAddress);

        // From 7 characters three times one more, and then 37 times two.
        Assert.Equal(84, store.Current.PenColour.Length);
        Assert.Equal(store.Current, new SettingsFile(File).Current);
    }

    [Fact]
    public void A_missing_file_gives_defaults() => Assert.Equal(new SarvSettings(), new SettingsFile(File).Current);

    [Fact]
    public void An_unknown_property_is_ignored() =>
        Assert.Equal(new SarvSettings { Muted = true }, Load("""{"Muted":true,"FromTheFuture":{"a":[1]}}"""));

    [Theory]
    [InlineData("""{"Muted":true,"Level":"Kindergarten"}""")]
    [InlineData("""{"Muted":true,"Level":77}""")]
    [InlineData("""{"Muted":true,"Quick":null}""")]
    [InlineData("""{"Muted":true,"Quick":{"ConnectionId":null,"Model":"m"}}""")]
    [InlineData("""{"Muted":true,"Captions":"perhaps"}""")]
    [InlineData("""{"Muted":true,"Preferences":null}""")]
    [InlineData("""{"Muted":true,"Preferences":"short notes"}""")]
    public void An_unusable_value_gives_the_default_for_that_setting_only(string json) =>
        Assert.Equal(new SarvSettings { Muted = true }, Load(json));

    [Theory]
    [InlineData("{oops")]
    [InlineData("[1,2]")]
    [InlineData("{\"Muted\":true,\"Muted\":false}")]
    [InlineData("")]
    public void A_damaged_file_gives_defaults_and_is_kept(string damaged)
    {
        Assert.Equal(new SarvSettings(), Load(damaged));
        Assert.Equal(damaged, System.IO.File.ReadAllText(File + ".old"));
    }

    [Fact]
    public void Saving_never_leaves_half_a_file()
    {
        var store = new SettingsFile(File);
        store.Save(new SarvSettings { Muted = true });
        var before = System.IO.File.ReadAllText(File);

        using (System.IO.File.Open(File, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => store.Save(new SarvSettings { Level = Level.PhD }));
        }

        Assert.Equal(before, System.IO.File.ReadAllText(File));
        Assert.Equal(new SarvSettings { Muted = true }, store.Current);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(File)!));
    }

    [Fact]
    public void Settings_of_a_newer_version_are_kept_beside_the_new_file()
    {
        const string newer = """{"Muted":true,"FromTheFuture":1}""";
        Load(newer);
        Assert.Equal(newer, System.IO.File.ReadAllText(File + ".old"));
        Assert.Equal(newer, System.IO.File.ReadAllText(File));
    }

    [Fact]
    public async Task A_file_locked_for_a_moment_is_waited_for()
    {
        new SettingsFile(File).Save(new SarvSettings { Muted = true });
        var locked = System.IO.File.Open(File, FileMode.Open, FileAccess.Read, FileShare.None);
        var loading = Task.Run(() => new SettingsFile(File).Current);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        locked.Dispose();
        Assert.True((await loading).Muted);
    }

    [Fact]
    public void A_file_that_stays_locked_is_not_taken_for_defaults()
    {
        new SettingsFile(File).Save(new SarvSettings { Muted = true });
        using var locked = System.IO.File.Open(File, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.ThrowsAny<IOException>(() => new SettingsFile(File));
    }

    private SarvSettings Load(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, json);
        return new SettingsFile(File).Current;
    }
}
