using System.Diagnostics;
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

    /// <summary>To .NET these are digits too.</summary>
    [Theory]
    [InlineData("x^२")]
    [InlineData(@"\text{क्षेत्रफल} = r^{२}")]
    [InlineData("v_{१२}")]
    public void Hindi_digits_do_not_lose_the_block(string latex) => Assert.True(Ink(latex) > 50);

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
    [InlineData("x^२", "x^२")]
    [InlineData("x_२ + y^2", "x_२ + y²")]
    [InlineData(@"\text{क्षेत्रफल} = r^{२}", "क्षेत्रफल = r^{२}")]
    [InlineData(@"\ce{H२O^२+}", "H२O^२+")]
    [InlineData(@"\frac{1", @"\frac{1")]
    [InlineData(@"\unknown{x}", @"\unknown{x}")]
    public void What_cannot_be_typeset_is_written_as_a_hand_would(string latex, string text)
    {
        var formula = new FormulaInk(latex, 32);
        Assert.False(formula.IsTypeset);
        Assert.Equal(text, formula.AsText);
    }

    /// <summary>
    /// Its parser calls itself for what is inside, and a full stack would end the whole program. Each of these is typed
    /// as often as fits into the longest formula that is typeset, and more often.
    /// </summary>
    [Theory]
    [InlineData("{")]
    [InlineData("{]")]
    [InlineData(@"{\}")]
    [InlineData(@"\left}{")]
    [InlineData("x^{")]
    [InlineData("x^")]
    [InlineData("^")]
    [InlineData("_ ")]
    [InlineData(@"^\,")]
    [InlineData(@"\left(")]
    [InlineData(@"\left(\right")]
    [InlineData(@"\begin{matrix}")]
    [InlineData(@"\begin{matrix}x\\")]
    [InlineData(@"\sqrt")]
    [InlineData(@"\sqrt[")]
    [InlineData(@"\sqrt[{]}")]
    [InlineData(@"x\over ")]
    [InlineData(@"x\atop ")]
    [InlineData(@"x\choose ")]
    [InlineData(@"\frac1")]
    [InlineData(@"\frac{1}")]
    [InlineData(@"\binom1")]
    [InlineData(@"\bar ")]
    [InlineData(@"\overline ")]
    [InlineData(@"\color{red}")]
    [InlineData(@"\mathrm ")]
    public void A_deeply_nested_formula_does_not_end_the_program(string nested)
    {
        const int smallStack = 512 * 1024;
        Exception? failed = null;
        var thread = new Thread(
            () => failed = Record.Exception(() =>
            {
                foreach (var often in new[] { 30, 60, 90, 280, 1900 / nested.Length, 5000 })
                {
                    var formula = new FormulaInk(string.Concat(Enumerable.Repeat(nested, often)) + "x", 32);
                    if (formula.IsTypeset)
                    {
                        using var shape = formula.Shape(_paper.Shapes);
                    }
                }
            }),
            smallStack);
        thread.Start();
        thread.Join();
        Assert.Null(failed);
    }

    /// <summary>Each bracket inside another one takes CSharpMath four times as long. With 16 that was 22 s, and nothing can stop it.</summary>
    [Theory]
    [InlineData(@"\left(x^{", @"}\right)")]
    [InlineData(@"_\left(", @"\right)")]
    [InlineData(@"\begin{pmatrix}x^{", @"}\end{pmatrix}")]
    [InlineData(@"\left(\begin{pmatrix}x_{", @"}\end{pmatrix}\right)")]
    public void Brackets_in_brackets_do_not_stop_the_board(string open, string close)
    {
        for (var often = 1; often <= 40; often++)
        {
            var clock = Stopwatch.StartNew();
            var isTypeset = new FormulaInk(string.Concat(Enumerable.Repeat(open, often)) + "x" + string.Concat(Enumerable.Repeat(close, often)), 32).IsTypeset;
            Assert.True(isTypeset || often > 3);
            Assert.InRange(clock.ElapsedMilliseconds, 0, 1000);
        }
    }

    [Fact]
    public void A_long_formula_that_is_not_deep_is_typeset()
    {
        Assert.True(new FormulaInk(string.Join(" + ", Enumerable.Range(1, 50).Select(i => $@"\alpha_{{{i}}} x^{{{i}}}")), 32).IsTypeset);
        Assert.True(new FormulaInk(string.Join(" + ", Enumerable.Range(1, 20).Select(i => $@"\left( \frac{{1}}{{{i}}} \right)")), 32).IsTypeset);
        Assert.True(new FormulaInk(string.Concat(Enumerable.Repeat(@"\alpha ", 100)), 32).IsTypeset);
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
