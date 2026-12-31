using Sarv.Core.Geometry;
using Sarv.Windows.Seeing;

namespace Sarv.Windows.Tests;

public class NameMatchTests
{
    private static readonly RectD Window = new(0, 0, 1000, 1000);
    private static readonly RectD Near = new(100, 100, 50, 20);

    [Theory]
    [InlineData("save", "Save")]
    [InlineData("Save button", "Save")]
    [InlineData("File menu", "&File")]
    [InlineData("Options", "Options…")]
    [InlineData("Options", "Options...")]
    [InlineData("Save & close", "Save && Close")]
    [InlineData("Search box", "Search")]
    [InlineData("Search box", "Search box")]
    [InlineData("Bold icon", "Bold (Ctrl+B)")]
    [InlineData("menu", "Menu")]
    [InlineData("सहेजें button", "सहेजें")]
    [InlineData("Save", "Autosave", false)]
    [InlineData("Save", "", false)]
    public void Names_match(string asked, string name, bool expected = true) => Assert.Equal(expected, Best(asked, (name, Near)) == 0);

    [Fact]
    public void The_same_name_wins_over_a_longer_one_that_is_nearer() =>
        Assert.Equal(1, Best("Save", ("Save As", Near), ("Save", new(700, 700, 50, 20))));

    [Fact]
    public void The_nearest_wins_among_equals() =>
        Assert.Equal(1, Best("Save", ("Save", new(700, 700, 50, 20)), ("Save", new(120, 100, 50, 20)), ("Save", new(100, 300, 50, 20))));

    /// <summary>A browser's page can have the name of its heading.</summary>
    [Fact]
    public void Something_that_fills_most_of_the_window_never_matches()
    {
        Assert.Null(Best("Cells", ("Cells", new(0, 0, 1000, 610))));
        Assert.Equal(0, Best("Cells", ("Cells", new(0, 0, 1000, 590))));
    }

    [Fact]
    public void Things_without_a_size_never_match() => Assert.Null(Best("Save", ("Save", new(100, 100, 0, 0))));

    /// <summary>Windows is asked only for names with this in them.</summary>
    [Theory]
    [InlineData("Save & close button", "close")]
    [InlineData("File menu", "file")]
    [InlineData("menu", "menu")]
    [InlineData(" & ", "")]
    public void The_longest_word_is_looked_for(string asked, string word) => Assert.Equal(word, NameMatch.WordToLookFor(asked));

    private static int? Best(string asked, params (string Name, RectD Bounds)[] found) => NameMatch.Best(asked, Near, Window, found);
}
