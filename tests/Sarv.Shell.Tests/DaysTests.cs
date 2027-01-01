using System.Globalization;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class DaysTests
{
    private static readonly DateTime Now = new(2027, 1, 2, 0, 30, 0);

    public DaysTests()
    {
        ResourceFile.Use();
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-IN");
    }

    [Theory]
    [InlineData("2027-01-02T00:10", "Today")]
    [InlineData("2027-01-01T23:50", "Yesterday")]
    [InlineData("2026-12-31T23:50", "31 December 2026")]
    public void A_day_is_said_as_people_say_it(string at, string said) =>
        Assert.Equal(said, Days.Name(DateTime.Parse(at, CultureInfo.InvariantCulture), Now));

    [Fact]
    public void In_the_same_year_the_year_is_left_out() =>
        Assert.Equal("7 March", Days.Name(new(2027, 3, 7), new(2027, 5, 1)));

    /// <summary>A clock that was wrong, or a file from another PC.</summary>
    [Fact]
    public void A_day_that_has_not_come_is_said_as_it_is() => Assert.Equal("3 January", Days.Name(new(2027, 1, 3), Now));
}
