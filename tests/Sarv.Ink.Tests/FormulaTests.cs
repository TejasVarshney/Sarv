using Sarv.Core.Boards;
using Sarv.Core.Script;

namespace Sarv.Ink.Tests;

public sealed class FormulaTests : IDisposable
{
    private static readonly TimeSpan Later = TimeSpan.FromHours(1);

    private readonly Paper _paper = new(620, 1000);
    private readonly BlockMaker _maker;

    public FormulaTests() => _maker = new(_paper.Context, Chalk.Dark);

    [Theory]
    [InlineData(@"\frac{-b \pm \sqrt{b^2-4ac}}{2a}")]
    [InlineData(@"\int_0^\infty e^{-x^2}\,dx = \frac{\sqrt{\pi}}{2}")]
    [InlineData(@"\nabla \cdot \vec{E} = \frac{\rho}{\varepsilon_0}")]
    [InlineData(@"\sum_{n=1}^{\infty} \frac{1}{n^2}")]
    [InlineData(@"\begin{pmatrix} a & b \\ c & d \end{pmatrix}")]
    [InlineData(@"\text{CO}_2 + \text{H}_2\text{O}")]
    [InlineData(@"\lim_{x \to 0} \frac{\sin x}{x} = 1")]
    public void Formulas_are_typeset(string latex)
    {
        Assert.True(new FormulaInk(latex, 32).IsTypeset);
        Assert.True(Ink(latex) > 200);
    }

    [Theory]
    [InlineData(@"\frac{1")]
    [InlineData(@"\unknown{x}")]
    [InlineData("")]
    public void Broken_formulas_are_written_as_text(string latex)
    {
        Assert.False(new FormulaInk(latex, 32).IsTypeset);
        if (latex.Length > 0)
        {
            Assert.True(Ink(latex) > 50);
        }
    }

    [Fact]
    public void A_wide_formula_is_shrunk_to_its_column()
    {
        using var ink = Make(string.Join(" + ", Enumerable.Range(1, 40).Select(i => $"x_{{{i}}}^2")));
        Assert.InRange(ink.Size.Width, 500, BoardLayout.Column);
        Assert.InRange(ink.Size.Height, 5, 60);
    }

    [Fact]
    public void It_is_there_within_1_5_s()
    {
        using var ink = Make(string.Join(" + ", Enumerable.Range(1, 40).Select(i => $"x_{{{i}}}^2")));
        using var small = Make("x");
        Assert.InRange(ink.Duration.TotalSeconds, 1, 1.5001);
        Assert.InRange(small.Duration.TotalSeconds, 0.1, 0.6);
    }

    [Fact]
    public void It_appears_from_left_to_right()
    {
        using var ink = Make(@"a + b + c + d + e + f + g + h");
        int Right(double share) => _paper.Ink(_paper.Paint(() => ink.Draw(_paper.Context, new(20, 20), ink.Duration * share, 1))).Max(p => p.X);
        var (early, middle, end) = (Right(0.25), Right(0.6), Right(1));
        Assert.True(early + 20 < middle && middle + 20 < end, $"{early}, {middle}, {end}");
    }

    [Theory]
    [InlineData("$x^2$", "x^2")]
    [InlineData("$$ x^2 $$", "x^2")]
    [InlineData(@"\(x^2\)", "x^2")]
    [InlineData(@"\[ x^2 \]", "x^2")]
    [InlineData("$", "$")]
    [InlineData(@"\ce{H2O}", @"\mathrm{H_{2}O}")]
    [InlineData(@"\ce{2H2 + O2 -> 2H2O}", @"\mathrm{2H_{2} + O_{2} \rightarrow 2H_{2}O}")]
    [InlineData(@"\ce{Ca(OH)2}", @"\mathrm{Ca(OH)_{2}}")]
    [InlineData(@"\ce{SO4^{2-}}", @"\mathrm{SO_{4}^{2-}}")]
    [InlineData(@"\ce{Na+}", @"\mathrm{Na^{+}}")]
    [InlineData(@"\ce{Ca^2+}", @"\mathrm{Ca^{2+}}")]
    [InlineData(@"\ce{A ->[heat] B}", @"\mathrm{A \rightarrow^{\text{heat}} B}")]
    [InlineData(@"\dfrac{1}{2} \boxed{x}", @"\frac{1}{2} {x}")]
    [InlineData(@"\text{50%} + 5\%", @"\text{50\%} + 5\%")]
    [InlineData("x² + ½y₁₀", @"x^{2} + \frac{1}{2}y_{10}")]
    [InlineData(@"\text{CO₂ gas}", @"\text{CO}_{2}\text{ gas}")]
    [InlineData(@"\begin{align*} a &= b \end{align*}", @"\begin{aligned} a &= b \end{aligned}")]
    [InlineData(@"\ce{N2 + 3H2 <=> 2NH3}", @"\mathrm{N_{2} + 3H_{2} \rightleftharpoons 2NH_{3}}")]
    public void What_is_around_a_formula_is_taken_off(string latex, string clean) =>
        Assert.Equal(clean, FormulaInk.Clean(latex));

    /// <summary>A sign that comes out as another one would teach something wrong.</summary>
    [Theory]
    [InlineData("x²³", "x^{23}")]
    [InlineData("½", @"\frac12")]
    [InlineData("¾", @"\frac34")]
    [InlineData("≤", @"\leq")]
    [InlineData("×", @"\times")]
    [InlineData("÷", @"\div")]
    [InlineData("±", @"\pm")]
    [InlineData("·", @"\cdot")]
    [InlineData("→", @"\rightarrow")]
    [InlineData("≠", @"\neq")]
    [InlineData("∞", @"\infty")]
    [InlineData("π", @"\pi")]
    [InlineData("Ω", @"\Omega")]
    public void A_sign_looks_like_its_command(string sign, string command)
    {
        using var first = Make(sign);
        using var second = Make(command);
        byte[] Paint(BlockInk ink) => _paper.Paint(() => ink.Draw(_paper.Context, new(20, 20), Later, 1));
        Assert.True(new FormulaInk(sign, 32).IsTypeset);
        Assert.Equal(Paint(second), Paint(first));
    }

    [Theory]
    [InlineData(@"\dfrac{1}{2} mv^2")]
    [InlineData(@"6\text{CO}_2 \xrightarrow{\text{light}} \text{O}_2")]
    [InlineData(@"\ce{CaCO3 ->[heat] CaO + CO2}")]
    [InlineData(@"\boxed{x = 2} \implies \textbf{Power} = I^2 R")]
    [InlineData(@"\bigl( \overrightarrow{AB} \bigr)")]
    [InlineData(@"\begin{align} a &= b \\ c &= d \end{align}")]
    [InlineData("\\text{CO₂} + 25\\,°C")]
    public void What_AIs_often_write_is_typeset(string latex) => Assert.True(new FormulaInk(latex, 32).IsTypeset);

    /// <summary>The mathematics font has no Hindi, and boxes in its place would help nobody.</summary>
    [Theory]
    [InlineData(@"\text{बल} = m \times a", "बल = m × a")]
    [InlineData(@"\text{गति} = \frac{\text{दूरी}}{\text{समय}}", "गति = दूरी / समय")]
    [InlineData(@"\text{चाल} = \frac{a + b}{2}", "चाल = (a + b) / 2")]
    [InlineData(@"\text{जल} = H_2O \rightarrow x^{2} \, \mathrm{cm}", "जल = H₂O → x² cm")]
    [InlineData(@"\text{जल} \xrightarrow{\text{ऊष्मा}} \text{भाप}", "जल → (ऊष्मा) भाप")]
    [InlineData(@"v_{\text{अंतिम}} = 50\%", "v_अंतिम = 50%")]
    [InlineData(@"\frac{1", @"\frac{1")]
    [InlineData(@"\unknown{x}", @"\unknown{x}")]
    public void What_cannot_be_typeset_is_written_as_a_hand_would(string latex, string text)
    {
        var formula = new FormulaInk(latex, 32);
        Assert.False(formula.IsTypeset);
        Assert.Equal(text, formula.AsText);
    }

    /// <summary>Its parser calls itself for each opening bracket, and a full stack would end the whole program.</summary>
    [Fact]
    public void A_deeply_nested_formula_does_not_end_the_program()
    {
        string[] deep =
        [
            new('{', 100_000), new string('{', 5000) + "x" + new string('}', 5000), string.Concat(Enumerable.Repeat(@"\sqrt", 20_000)) + " x",
            string.Concat(Enumerable.Repeat(@"\left(", 5000)), string.Concat(Enumerable.Repeat(@"\frac{1}{", 3000)), string.Concat(Enumerable.Repeat("x^", 5000)) + "x",
            string.Concat(Enumerable.Repeat(@"\bar ", 200)) + "x", string.Concat(Enumerable.Repeat(@"\begin{matrix}", 60)),
        ];
        var worst = new Thread(() => Assert.All(deep, latex => _ = new FormulaInk(latex, 32).IsTypeset), 512 * 1024);
        worst.Start();
        worst.Join();
    }

    public void Dispose()
    {
        _maker.Dispose();
        _paper.Dispose();
    }

    private BlockInk Make(string latex) =>
        _maker.Make(new("b1", Guid.NewGuid(), Writer.Teacher, new Formula(latex, null)), BoardLayout.Column, 832);

    private int Ink(string latex)
    {
        using var ink = Make(latex);
        return _paper.Ink(_paper.Paint(() => ink.Draw(_paper.Context, new(20, 20), Later, 1))).Count();
    }
}
