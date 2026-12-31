using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Ink.Tests;

public class HandwritingTests
{
    private static readonly Handwriting Hand = Handwriting.Shared;

    [Theory]
    [InlineData("न")]
    [InlineData("n")]
    [InlineData("क्षेत्र")]
    [InlineData("हिन्दी")]
    [InlineData("क्\u200Dष")]
    [InlineData("Nucleus 0123456789 °±×÷")]
    public void Devanagari_and_Latin_use_the_same_font(string text) =>
        Assert.Equal([(text, "Kalam")], Hand.Fonts(text));

    [Theory]
    [InlineData("A→b", "→")]
    [InlineData("H₂O", "₂")]
    [InlineData("sinθx", "θ")]
    [InlineData("mΔv", "Δ")]
    public void A_missing_sign_falls_back(string text, string sign)
    {
        var parts = Hand.Fonts(text);
        Assert.Equal([text[..1], sign, text[^1..]], parts.Count == 3 ? [parts[0].Text[..1], parts[1].Text, parts[2].Text[^1..]] : [.. parts.Select(p => p.Text)]);
        Assert.Equal(("Kalam", "Kalam"), (parts[0].Font, parts[2].Font));
        Assert.NotEqual("Kalam", parts[1].Font);
        Assert.True(Hand.Has(parts[1].Font, sign), $"{parts[1].Font} has no {sign} either.");
    }

    [Fact]
    public void Text_with_a_missing_sign_is_as_high_as_other_text()
    {
        using var plain = new PreparedInk(new WrittenText("HO", new(0, 0)), 7, new("#FF3B6B", 1));
        using var mixed = new PreparedInk(new WrittenText("H₂O → θ", new(0, 0)), 7, new("#FF3B6B", 1));
        Assert.Equal(plain.LabelSize.Y, mixed.LabelSize.Y, 0.5f);
    }

    [Fact]
    public void Long_text_goes_on_in_a_new_line()
    {
        var style = new InkStyle("#FF3B6B", 1);
        using var one = new PreparedInk(new WrittenText("Cell", new(0, 0)), 7, style);
        using var many = new PreparedInk(new WrittenText(string.Join(' ', Enumerable.Repeat("Cell wall", 40)), new(0, 0)), 7, style);
        Assert.InRange(many.LabelSize.X, 300, 900);
        Assert.True(many.LabelSize.Y > one.LabelSize.Y * 3);
    }

    [Theory]
    [InlineData("#FF3B6B", 1f, 0.23f, 0.42f)]
    [InlineData("#00ff80", 0f, 1f, 0.5f)]
    [InlineData("pink?", 1f, 0.23f, 0.42f)]
    [InlineData("", 1f, 0.23f, 0.42f)]
    public void A_colour_that_cannot_be_read_gives_the_normal_one(string colour, float r, float g, float b)
    {
        var pen = new InkStyle(colour, 1).Pen;
        Assert.Equal(r, pen.R, 0.01f);
        Assert.Equal(g, pen.G, 0.01f);
        Assert.Equal(b, pen.B, 0.01f);
    }
}
