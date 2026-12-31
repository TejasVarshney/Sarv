namespace Sarv.Windows.Tests;

/// <summary>Against a stand-in for the registry: the owner's start-up list is never touched.</summary>
public class StartWithWindowsTests
{
    private const string ThisProgram = @"C:\Program Files\Sarv\Sarv.exe";

    [Fact]
    public void Turning_it_on_adds_this_program_in_quotes()
    {
        var list = new FakeStartList();
        StartWithWindows.Set(true, list, ThisProgram);
        Assert.Equal($"\"{ThisProgram}\"", list.Entries["Sarv"]);
        Assert.True(StartWithWindows.IsOnIn(list, ThisProgram));
    }

    [Fact]
    public void Turning_it_off_removes_only_ours()
    {
        var list = new FakeStartList { Entries = { ["Other"] = "other.exe" } };
        StartWithWindows.Set(true, list, ThisProgram);
        StartWithWindows.Set(false, list, ThisProgram);
        StartWithWindows.Set(false, list, ThisProgram);
        Assert.Equal(["Other"], list.Entries.Keys);
        Assert.False(StartWithWindows.IsOnIn(list, ThisProgram));
    }

    /// <summary>After Sarv was moved, Windows would start nothing.</summary>
    [Fact]
    public void An_entry_for_another_place_does_not_count()
    {
        var list = new FakeStartList { Entries = { ["Sarv"] = @"""D:\Old\Sarv.exe""" } };
        Assert.False(StartWithWindows.IsOnIn(list, ThisProgram));
        StartWithWindows.Set(true, list, ThisProgram);
        Assert.True(StartWithWindows.IsOnIn(list, ThisProgram));
    }

    private sealed class FakeStartList : StartWithWindows.IStartList
    {
        public Dictionary<string, string> Entries { get; } = [];

        public string? this[string name]
        {
            get => Entries.GetValueOrDefault(name);
            set
            {
                if (value is null)
                {
                    Entries.Remove(name);
                }
                else
                {
                    Entries[name] = value;
                }
            }
        }
    }
}
