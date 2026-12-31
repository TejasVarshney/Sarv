using Sarv.Core.Boards;

namespace Sarv.Core.Tests.Boards;

public class DepthWishTests
{
    [Theory]
    [InlineData("Explain this in depth", true)]
    [InlineData("go deeper", true)]
    [InlineData("teach me this properly", true)]
    [InlineData("make notes on this", true)]
    [InlineData("इसे विस्तार से समझाओ", true)]
    [InlineData("iske notes banao", true)]
    [InlineData("What is the depth of this lake?", false)]
    [InlineData("What does this note say?", false)]
    [InlineData("Where is the nucleus?", false)]
    public void Depth(string question, bool wanted) => Assert.Equal(wanted, DepthWish.IsIn(question));

    [Theory]
    [InlineData("Tell me about cells in detail")]
    [InlineData("Teach it step by step in depth")]
    [InlineData("Please open the board")]
    [InlineData("ब्लैकबोर्ड पर दिखाओ")]
    [InlineData("इसके नोट्स बनाओ")]
    [InlineData("isko gehrai se samjhao")]
    public void The_other_phrases_count_too(string question) => Assert.True(DepthWish.IsIn(question));

    [Theory]
    [InlineData("In DEPTH, please: how does it work?")]
    [InlineData("Can you give me an in-depth answer?")]
    [InlineData("Could you \"go  deeper\"?")]
    [InlineData("इसे विस्तार से।")]
    public void Case_and_punctuation_do_not_matter(string question) => Assert.True(DepthWish.IsIn(question));

    /// <summary>The dot below can be a sign of its own or part of the letter, or be left out.</summary>
    [Fact]
    public void Hindi_with_the_dot_below_is_the_same() => Assert.True(DepthWish.IsIn("फ़ोटो के नोट्स बनाओ"));

    [Theory]
    [InlineData("What goes on within depths like these?")]
    [InlineData("Why did the captain details the plan?")]
    [InlineData("")]
    [InlineData("?!")]
    public void Parts_of_words_do_not_count(string question) => Assert.False(DepthWish.IsIn(question));
}
