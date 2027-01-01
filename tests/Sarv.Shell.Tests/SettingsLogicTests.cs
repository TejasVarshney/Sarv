using Sarv.Core.Boards;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Sarv.Core.Settings;
using Sarv.Fakes;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public sealed class SettingsLogicTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Sarv.Shell.Tests", Guid.NewGuid().ToString("N"));
    private readonly FakeAiChecks _checks = new();
    private readonly SecretsThatMayNotBeRead _secrets = new();
    private readonly FakeSettings _store = new(new() { Age = AgeBand.Adult });

    public SettingsLogicTests()
    {
        ResourceFile.Use();
        Directory.CreateDirectory(Private);
        Directory.CreateDirectory(Saved);
    }

    private string Private => Path.Combine(_folder, "private");

    private string Saved => Path.Combine(_folder, "saved");

    private SettingsLogic Logic(ISettingsStore? store = null) => new(store ?? _store, _secrets, _checks, new(Private, Saved));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(AgeBand.NotAsked)]
    [InlineData(AgeBand.Under13, "api")]
    [InlineData(AgeBand.From13To17, "api", "codex")]
    [InlineData(AgeBand.Adult, "claude-code", "codex", "api")]
    public void Only_allowed_connections_are_offered(AgeBand age, params string[] connections) =>
        Assert.Equal(connections, Logic(new FakeSettings(new() { Age = age })).Offers.Select(o => o.ConnectionId));

    [Fact]
    public void Changing_the_age_to_one_that_forbids_the_AI_picks_the_first_allowed_with_its_normal_model()
    {
        _store.Save(_store.Current with { Quick = new("claude-code", "claude-haiku-5-5") });
        Logic().SetAge(AgeBand.From13To17);
        Assert.Equal((AgeBand.From13To17, new AiChoice("api", "")), (_store.Current.Age, _store.Current.Quick));
    }

    [Fact]
    public void Changing_the_age_keeps_an_AI_that_is_still_allowed()
    {
        var chosen = new AiChoice("codex", "fake-codex");
        _store.Save(_store.Current with { Quick = chosen });
        Logic().SetAge(AgeBand.From13To17);
        Assert.Equal(chosen, _store.Current.Quick);
    }

    [Fact]
    public void Choosing_an_AI_takes_its_normal_model_and_a_model_can_be_chosen_after_that()
    {
        var logic = Logic();
        logic.ChooseAi("codex");
        Assert.Equal(new("codex", "fake-codex"), _store.Current.Quick);
        logic.ChooseAi("claude-code");
        logic.ChooseModel("claude-haiku-5-5");
        Assert.Equal(new("claude-code", "claude-haiku-5-5"), _store.Current.Quick);
    }

    [Fact]
    public void An_AI_that_the_age_forbids_cannot_be_chosen()
    {
        _store.Save(_store.Current with { Age = AgeBand.Under13, Quick = new("api", "claude-sonnet-5-6") });
        Logic().ChooseAi("claude-code");
        Assert.Equal("api", _store.Current.Quick.ConnectionId);
    }

    [Fact]
    public void Deep_can_be_another_AI()
    {
        var (logic, quick) = (Logic(), _store.Current.Quick);
        Assert.Null(logic.ChosenForBoard);
        Assert.Null(logic.ChooseDeep("codex"));
        Assert.Equal((quick, new AiChoice("codex", "fake-codex"), "Codex"), (_store.Current.Quick, _store.Current.Deep, logic.ChosenForBoard?.Name));
        logic.ChooseDeepModel("another");
        Assert.Equal((quick, new AiChoice("codex", "another")), (_store.Current.Quick, _store.Current.Deep));

        // The other way round too.
        logic.ChooseModel("claude-haiku-5-5");
        Assert.Equal("another", _store.Current.Deep?.Model);
        Assert.Null(logic.ChooseDeep(null));
        Assert.Null(_store.Current.Deep);
        Assert.Equal(_store.Current.Quick, _store.Current.Ai(forBoard: true));
        Assert.Null(logic.ChooseDeepModel("nobody has it"));
        Assert.Null(_store.Current.Deep);
    }

    [Fact]
    public void An_AI_for_the_board_that_the_age_forbids_is_not_used()
    {
        _store.Save(_store.Current with { Quick = new("codex", "fake-codex"), Deep = new("claude-code", "claude-opus-5-6") });
        Logic().SetAge(AgeBand.From13To17);
        Assert.Equal((new AiChoice("codex", "fake-codex"), null), (_store.Current.Quick, _store.Current.Deep));
        Logic().ChooseDeep("claude-code");
        Assert.Null(_store.Current.Deep);

        var allowed = new AiChoice("codex", "fake-codex");
        _store.Save(_store.Current with { Age = AgeBand.Adult, Quick = new("claude-code", "x"), Deep = allowed });
        Logic().SetAge(AgeBand.From13To17);
        Assert.Equal((new AiChoice("api", ""), allowed), (_store.Current.Quick, _store.Current.Deep));
    }

    /// <summary>There is one address and one key for both.</summary>
    [Fact]
    public void Another_provider_has_other_models_for_the_board_too()
    {
        var logic = Logic();
        logic.ChooseDeep("api");
        logic.ChooseDeepModel("big");
        logic.ChooseAddress("https://openrouter.ai/api/v1");
        Assert.Equal((new SarvSettings().Quick, new AiChoice("api", "")), (_store.Current.Quick, _store.Current.Deep));
    }

    [Fact]
    public void A_preference_is_remembered_and_can_be_removed()
    {
        var path = Path.Combine(Private, "settings.json");
        var logic = Logic(new SettingsFile(path));
        foreach (var wish in new[] { "short notes", "examples from cricket", "short notes" })
        {
            Assert.Null(logic.Change(s => s with { Preferences = [.. s.Preferences, wish] }));
        }

        Assert.Equal(["short notes", "examples from cricket"], logic.Settings.Preferences);
        Assert.Null(logic.RemovePreference("short notes"));
        Assert.Null(logic.RemovePreference("was never there"));
        Assert.Equal(["examples from cricket"], new SettingsFile(path).Current.Preferences);
    }

    [Fact]
    public void A_stored_key_is_never_given_to_the_page()
    {
        var logic = Logic();
        Assert.False(logic.HasKey);
        logic.SaveKey("  sk-ant-secret\r\n");
        Assert.True(logic.HasKey);
        Assert.Equal("sk-ant-secret", _secrets.Written["api-key https://api.openai.com"]);
        Assert.Equal(0, _secrets.Reads);
        Assert.DoesNotContain(typeof(SettingsLogic).GetProperties(), p => p.PropertyType == typeof(string) && p.Name.Contains("Key", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_provider_has_a_key_of_its_own()
    {
        var logic = Logic();
        logic.ChooseAi("api");
        logic.SaveKey("one");
        logic.ChooseModel("big");
        Assert.Null(logic.ChooseAddress("https://openrouter.ai/api/v1"));
        Assert.Equal(("OpenRouter", false, ""), (logic.Provider.Name, logic.HasKey, _store.Current.Quick.Model));
        logic.SaveKey("two");
        logic.ChooseAddress("https://api.openai.com/v1");
        Assert.True(logic.HasKey);

        // One that the student typed, and leaves again.
        Assert.Null(logic.ChooseAddress("ai.school.example/v1/chat/completions"));
        Assert.Equal(("https://ai.school.example/v1", "Another one"), (_store.Current.ApiAddress, logic.Provider.Name));
        logic.SaveKey("three");
        logic.ChooseAddress("https://api.openai.com/v1");
        Assert.Equal(["one", "two"], _secrets.Written.Values.Order());
        logic.DeleteEverything(savedDrawingsToo: false);
        Assert.Empty(_secrets.Written);
    }

    [Fact]
    public void An_address_that_is_none_is_said_and_changes_nothing()
    {
        Assert.False(string.IsNullOrWhiteSpace(Logic().ChooseAddress("http://api.example.com/v1")));
        Assert.Equal("https://api.openai.com/v1", _store.Current.ApiAddress);
    }

    [Fact]
    public void An_empty_key_does_not_replace_the_stored_one()
    {
        var logic = Logic();
        logic.SaveKey("sk-ant-secret");
        logic.SaveKey("   ");
        Assert.Equal("sk-ant-secret", _secrets.Written["api-key https://api.openai.com"]);
        logic.RemoveKey();
        Assert.False(logic.HasKey);
    }

    [Fact]
    public void A_key_that_Windows_does_not_store_or_remove_is_said_without_showing_it()
    {
        var logic = new SettingsLogic(_store, new RefusingSecrets(), _checks, new(Private, Saved));
        Assert.Null(Logic().SaveKey("sk-ant-secret"));
        foreach (var said in new[] { logic.SaveKey("sk-ant-secret"), logic.RemoveKey() })
        {
            Assert.False(string.IsNullOrWhiteSpace(said));
            Assert.DoesNotContain("sk-ant-secret", said, StringComparison.Ordinal);
        }

        // Everything else still goes, and the student hears that the key is still there.
        File.WriteAllText(Path.Combine(Private, "log.txt"), "x");
        Assert.Single(logic.DeleteEverything(false));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Private));
    }

    [Fact]
    public void Each_change_is_saved_at_once()
    {
        var path = Path.Combine(Private, "settings.json");
        var logic = Logic(new SettingsFile(path));
        Assert.Null(logic.Change(s => s with { Level = Level.PhD }));
        Assert.Equal(Level.PhD, new SettingsFile(path).Current.Level);
        logic.SetAge(AgeBand.Adult);
        Assert.Equal(AgeBand.Adult, new SettingsFile(path).Current.Age);
    }

    [Fact]
    public void A_change_that_cannot_be_saved_is_said_and_does_not_count()
    {
        var logic = Logic(new FullDisk());
        Assert.False(string.IsNullOrWhiteSpace(logic.Change(s => s with { Muted = true })));
        Assert.False(logic.Settings.Muted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Delete_everything_removes_settings_keys_and_private_files_but_asks_about_saved_drawings(bool drawingsToo)
    {
        var path = Path.Combine(Private, "settings.json");
        var store = new SettingsFile(path);
        var logic = Logic(store);
        logic.SetAge(AgeBand.Adult);
        logic.SaveKey("sk-ant-secret");
        Directory.CreateDirectory(Path.Combine(Private, "models"));
        File.WriteAllText(Path.Combine(Private, "models", "speech.bin"), "x");
        File.WriteAllText(Path.Combine(Private, "log.txt"), "x");
        File.WriteAllText(Path.Combine(Saved, "today.sarv"), "x");
        File.WriteAllText(Path.Combine(Saved, "today.png"), "x");
        File.WriteAllText(Path.Combine(Saved, "homework.docx"), "the student's own");

        Assert.Equal(1, logic.SavedDrawings);
        Assert.Empty(logic.DeleteEverything(drawingsToo));

        Assert.Equal(new SarvSettings(), store.Current);
        Assert.Empty(_secrets.Written);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Private));
        Assert.Equal(!drawingsToo, File.Exists(Path.Combine(Saved, "today.sarv")));
        Assert.Equal(!drawingsToo, File.Exists(Path.Combine(Saved, "today.png")));
        Assert.True(File.Exists(Path.Combine(Saved, "homework.docx")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Boards_go_with_the_saved_drawings(bool drawingsToo)
    {
        var boards = Directory.CreateDirectory(Path.Combine(Saved, "Boards")).FullName;
        File.WriteAllText(Path.Combine(Saved, "today.sarv"), "x");
        File.WriteAllText(Path.Combine(boards, "Cells.sarvboard"), "x");
        File.WriteAllText(Path.Combine(boards, "कोशिका (2).sarvboard"), "x");
        File.WriteAllText(Path.Combine(boards, "Atoms.sarvboard.part"), "never finished");
        Assert.Equal(3, Logic().SavedDrawings);
        Assert.Empty(Logic().DeleteEverything(drawingsToo));

        // With nothing left in it, the folder goes too.
        Assert.Equal(!drawingsToo, Directory.Exists(boards));
        Assert.Equal(!drawingsToo, File.Exists(Path.Combine(boards, "Cells.sarvboard")));
        Assert.Equal(!drawingsToo, File.Exists(Path.Combine(boards, "कोशिका (2).sarvboard")));
        Assert.False(File.Exists(Path.Combine(boards, "Atoms.sarvboard.part")));
        Assert.Equal(drawingsToo ? 0 : 3, Logic().SavedDrawings);
    }

    /// <summary>They can have any name, so they are known by what is inside.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Exported_boards_go_with_the_saved_drawings(bool drawingsToo)
    {
        string[] ours = ["Cells.pdf", "Cells-2.png", "renamed by the student.PNG"], others = ["holiday.png", "homework.pdf", "about Sarv.txt"];
        Array.ForEach(ours, f => File.WriteAllText(Path.Combine(Saved, f), $"%PDF-1.7 {ExportMark.Words}"));
        File.WriteAllText(Path.Combine(Saved, others[0]), "the student's own");
        File.WriteAllText(Path.Combine(Saved, others[1]), "the student's own");
        File.WriteAllText(Path.Combine(Saved, others[2]), ExportMark.Words);
        var unfinished = Path.Combine(Saved, "0123" + ExportMark.Unfinished);
        File.WriteAllText(unfinished, "x");
        Assert.Equal(3, Logic().SavedDrawings);
        Assert.Empty(Logic().DeleteEverything(drawingsToo));
        Assert.All(ours, f => Assert.Equal(!drawingsToo, File.Exists(Path.Combine(Saved, f))));
        Assert.All(others, f => Assert.True(File.Exists(Path.Combine(Saved, f)), f));
        Assert.False(File.Exists(unfinished));
    }

    [Fact]
    public void A_picture_that_another_program_holds_is_said_and_the_rest_still_goes()
    {
        var (held, other) = (Path.Combine(Saved, "a.pdf"), Path.Combine(Saved, "b.pdf"));
        File.WriteAllText(other, ExportMark.Words);
        using var hold = new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None);
        Assert.Equal(1, Logic().SavedDrawings);
        Assert.Equal([held], Logic().DeleteEverything(savedDrawingsToo: true));
        Assert.False(File.Exists(other));
    }

    /// <summary>It is the picture of a saved drawing, and could be an exported board as well.</summary>
    [Fact]
    public void A_held_file_is_said_once()
    {
        var (drawing, held) = (Path.Combine(Saved, "today.sarv"), Path.Combine(Saved, "today.png"));
        File.WriteAllText(drawing, "x");
        using var hold = new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None);
        Assert.Equal([held], Logic().DeleteEverything(savedDrawingsToo: true));
    }

    [Fact]
    public void What_the_student_put_beside_the_boards_stays()
    {
        var boards = Directory.CreateDirectory(Path.Combine(Saved, "Boards")).FullName;
        File.WriteAllText(Path.Combine(boards, "Cells.sarvboard"), "x");
        File.WriteAllText(Path.Combine(boards, "homework.docx"), "the student's own");
        Assert.Empty(Logic().DeleteEverything(savedDrawingsToo: true));
        Assert.Equal([Path.Combine(boards, "homework.docx")], Directory.GetFiles(boards));
    }

    [Fact]
    public void A_board_that_another_program_holds_is_said()
    {
        var board = Path.Combine(Directory.CreateDirectory(Path.Combine(Saved, "Boards")).FullName, "Cells.sarvboard");
        using var hold = new FileStream(board, FileMode.Create, FileAccess.Write, FileShare.None);
        Assert.Equal([board], Logic().DeleteEverything(savedDrawingsToo: true));
    }

    /// <summary>A PC that goes off while a drawing is being saved leaves these, with a picture of the screen in them.</summary>
    [Theory]
    [InlineData("2027-01-01 10.20.30.png.part", false)]
    [InlineData("2027-01-01 10.20.30-2.png.part", false)]
    [InlineData("2027-01-01 10.20.30 (2).sarv.part", false)]
    [InlineData("film.png.part", true)]
    [InlineData("2027-01-01 10.20.30.part", true)]
    public void Delete_everything_removes_drawings_that_were_never_finished(string name, bool stays)
    {
        var file = Path.Combine(Saved, name);
        File.WriteAllText(file, "x");
        Assert.Empty(Logic().DeleteEverything(false));
        Assert.Equal(stays, File.Exists(file));
    }

    [Fact]
    public void Delete_everything_says_what_another_program_holds_and_removes_the_rest()
    {
        var held = Path.Combine(Private, "a-held.bin");
        var other = Path.Combine(Private, "b-other.bin");
        File.WriteAllText(other, "x");
        using var hold = new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None);
        Assert.Equal([held], Logic().DeleteEverything(false));
        Assert.False(File.Exists(other));
    }

    [Fact]
    public void Delete_everything_does_not_claim_to_be_done_when_the_settings_could_not_be_forgotten() =>
        Assert.Equal([Path.Combine(Private, "settings.json")], Logic(new FullDisk()).DeleteEverything(false));

    [Fact]
    [SupportedOSPlatform("windows")]
    public void Delete_everything_names_a_folder_that_Windows_does_not_let_it_read()
    {
        var closed = Directory.CreateDirectory(Path.Combine(Private, "closed"));
        File.WriteAllText(Path.Combine(closed.FullName, "x.bin"), "x");
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var rights = closed.GetAccessControl();
        rights.AddAccessRule(rule);
        closed.SetAccessControl(rights);
        try
        {
            Assert.Equal([Private], Logic().DeleteEverything(false));
        }
        finally
        {
            rights.RemoveAccessRule(rule);
            closed.SetAccessControl(rights);
        }
    }

    [Fact]
    public void What_is_sent_leaves_nothing_out()
    {
        Assert.Contains("last answer you heard", Logic().WhatIsSent, StringComparison.Ordinal);
        Assert.Contains("Test", Logic().WhatIsSent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hold the key")]
    [InlineData("typed question")]
    [InlineData("Go deeper, Retry and Continue")]
    [InlineData("a picture of the screen or of the blackboard")]
    [InlineData("While the blackboard is open, the picture is of the screen it is on, with any window that lies over it")]
    [InlineData("The first question on an empty blackboard sends the page it was opened from, unless a window lies over the blackboard")]
    [InlineData("or with the same picture as before")]
    [InlineData("what you always want")]
    [InlineData("The Test button sends a small built-in picture and question, with your level and language")]
    [InlineData("Wikipedia")]
    public void What_is_sent_names_everything_that_sends(string what) => Assert.Contains(what, Logic().WhatIsSent, StringComparison.Ordinal);

    [Fact]
    public void What_is_sent_names_the_AI_for_the_board_too()
    {
        var logic = Logic();
        logic.ChooseAi("codex");
        Assert.DoesNotContain("Claude Code", logic.WhatIsSent, StringComparison.Ordinal);
        logic.ChooseDeep("claude-code");
        Assert.Contains("On the blackboard, Claude Code gets", logic.WhatIsSent, StringComparison.Ordinal);
        Assert.Contains("email address", logic.WhatIsSent, StringComparison.Ordinal);
    }

    /// <summary>Claude Code writes it into the first question by itself, and has no switch for it.</summary>
    [Fact]
    public void What_is_sent_says_that_Claude_Code_adds_the_email_address()
    {
        Assert.Contains("email address", Logic().WhatIsSent, StringComparison.Ordinal);
        Logic().ChooseAi("codex");
        Assert.DoesNotContain("email address", Logic().WhatIsSent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_students_picture_of_who_gets_what_names_the_chosen_AI()
    {
        Assert.Contains("Claude Code", Logic().WhatIsSent, StringComparison.Ordinal);
        Logic().ChooseAi("codex");
        Assert.Contains("Codex", Logic().WhatIsSent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("#FF3B6B", 0xFF3B6B)]
    [InlineData("#00ff00", 0x00FF00)]
    [InlineData("red", 0xFF3B6B)]
    [InlineData("", 0xFF3B6B)]
    [InlineData("#12345", 0xFF3B6B)]
    [InlineData("#GG0000", 0xFF3B6B)]
    public void A_pen_colour_that_was_spoilt_by_hand_is_the_normal_one(string saved, int colour) => Assert.Equal(colour, PenColours.Read(saved));

    /// <summary>At least 3 to 1 against white and against black, the least for things that are not text.</summary>
    [Fact]
    public void Every_pen_colour_shows_on_light_and_dark()
    {
        Assert.Equal(6, PenColours.All.Count);
        Assert.Contains(PenColours.All, p => p.Colour == new SarvSettings().PenColour);
        foreach (var (colour, _) in PenColours.All)
        {
            var light = Brightness(PenColours.Read(colour));
            Assert.True(1.05 / (light + 0.05) >= 3, $"{colour} on white");
            Assert.True((light + 0.05) / 0.05 >= 3, $"{colour} on black");
        }

        static double Brightness(int c)
        {
            static double Part(int v) => v / 255.0 is var s && s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            return (0.2126 * Part((c >> 16) & 0xFF)) + (0.7152 * Part((c >> 8) & 0xFF)) + (0.0722 * Part(c & 0xFF));
        }
    }

    private sealed class SecretsThatMayNotBeRead : ISecretStore
    {
        public Dictionary<string, string> Written { get; } = [];

        public int Reads { get; private set; }

        public bool Has(string name) => Written.ContainsKey(name);

        public string? Read(string name)
        {
            Reads++;
            return Written.GetValueOrDefault(name);
        }

        public void Write(string name, string secret) => Written[name] = secret;

        public void Delete(string name) => Written.Remove(name);
    }

    private sealed class RefusingSecrets : ISecretStore
    {
        public bool Has(string name) => true;

        public string? Read(string name) => null;

        public void Write(string name, string secret) => throw new InvalidOperationException($"No room for {secret}.");

        public void Delete(string name) => throw new InvalidOperationException("Not allowed.");
    }

    private sealed class FullDisk : ISettingsStore
    {
        public event Action<SarvSettings>? Changed
        {
            add { }
            remove { }
        }

        public SarvSettings Current { get; } = new();

        public void Save(SarvSettings settings) => throw new IOException("There is not enough space on the disk.");
    }
}
