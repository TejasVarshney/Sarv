using Sarv.Windows.Sound;

namespace Sarv.Windows.Tests;

public class SpokenTextTests
{
    [Theory]
    [InlineData("H₂O", "H 2 O")]
    [InlineData("Water is H₂O.", "Water is H 2 O.")]
    [InlineData("CO₂ and C₆H₁₂O₆", "C O 2 and C 6 H 12 O 6")]
    [InlineData("Na₂CO₃", "Na 2 C O 3")]
    [InlineData("x₁ is first", "x 1 is first")]
    [InlineData("x²", "x squared")]
    [InlineData("Add x² + y³, then stop.", "Add x squared + y cubed, then stop.")]
    [InlineData("10⁶ or 10⁻³", "10 to the power 6 or 10 to the power minus 3")]
    [InlineData("Ca²⁺ and Cl⁻", "Ca 2 plus and Cl minus")]
    [InlineData("A → B", "A gives B")]
    [InlineData("A→B", "A gives B")]
    [InlineData("25°C", "25 degrees Celsius")]
    [InlineData("At 25 °C, it melts.", "At 25 degrees Celsius, it melts.")]
    [InlineData("What is f(x) = 2x + 1 ?  Two  spaces stay.", "What is f(x) = 2x + 1 ?  Two  spaces stay.")]
    [InlineData("DNA and ATP", "DNA and ATP")]
    [InlineData("", "")]
    public void Signs_become_words_in_English(string text, string spoken) => Assert.Equal(spoken, SpokenText.For(text));

    [Theory]
    [InlineData("H₂O में दो hydrogen होते हैं", "H 2 O में दो hydrogen होते हैं")]
    [InlineData("यह x² है।", "यह x का वर्ग है।")]
    [InlineData("यह x³ है।", "यह x का घन है।")]
    [InlineData("पानी 100°C पर उबलता है।", "पानी 100 डिग्री सेल्सियस पर उबलता है।")]
    [InlineData("बर्फ → पानी", "बर्फ से पानी")]
    [InlineData("यह 10⁻³ है", "यह 10 की घात माइनस 3 है")]
    [InlineData("क्षेत्र और हिन्दी", "क्षेत्र और हिन्दी")]
    public void Signs_become_words_in_Hindi(string text, string spoken) => Assert.Equal(spoken, SpokenText.For(text));
}
