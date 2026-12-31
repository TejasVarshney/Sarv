namespace Sarv.Ink.Tests;

public class TextRevealTests
{
    [Theory]
    [InlineData("Cell", new[] { "C", "e", "l", "l" })]
    [InlineData("क्षेत्र", new[] { "क्षे", "त्र" })]
    [InlineData("हिन्दी", new[] { "हि", "न्दी" })]
    [InlineData("क्\u200Dष", new[] { "क्\u200Dष" })]
    [InlineData("केंद्रक है", new[] { "कें", "द्र", "क", " ", "है" })]
    [InlineData("é👩‍🔬", new[] { "é", "👩‍🔬" })]
    [InlineData("", new string[0])]
    public void Text_is_revealed_in_whole_written_units(string text, string[] units) => Assert.Equal(units, TextReveal.Units(text));
}
