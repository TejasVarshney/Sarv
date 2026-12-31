using System.Text.RegularExpressions;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class TextsTests
{
    [Fact]
    public void Every_text_is_in_the_resource_file()
    {
        var names = Enum.GetNames<Text>();
        Assert.Equal([], names.Where(n => !ResourceFile.All.TryGetValue(n, out var text) || string.IsNullOrWhiteSpace(text)));
        Assert.Empty(ResourceFile.All.Keys.Except(names));
    }

    [Fact]
    public void A_text_can_have_something_put_into_it()
    {
        // Not through the shared source, which other tests use at the same time.
        Assert.Equal("It took 2 s", Texts.Fill("It took {0} s", 2));
    }

    [Fact]
    public void No_text_has_the_marks_of_a_forgotten_place()
    {
        Assert.DoesNotContain(ResourceFile.All.Values, t => Regex.IsMatch(t, "TODO|TBD|  "));
    }
}
