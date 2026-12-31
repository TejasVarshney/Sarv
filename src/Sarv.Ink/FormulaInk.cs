using System.Drawing;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using CSharpMath.Atom;
using CSharpMath.Atom.Atoms;
using CSharpMath.Rendering.BackEnd;
using CSharpMath.Rendering.FrontEnd;
using Vortice.Direct2D1;
using CSharpMathPath = CSharpMath.Rendering.FrontEnd.Path;

namespace Sarv.Ink;

/// <summary>
/// A formula in LaTeX as one shape, set by CSharpMath in its own mathematics font. It depends on no graphics card.
/// </summary>
internal sealed partial class FormulaInk : MathPainter<FormulaInk.Outline, Color>
{
    private const int LongestTypeset = 2000;

    // Tried with a stack of 512 KB: one kind of nesting alone goes well to more than 80 or 120, whichever it is. Both
    // limits together stay below that.
    private const int DeepestTypeset = 30;
    private const int MostNesting = 60;

    // Each of these inside another one takes four times as long: 14 of them 2.6 s, and 16 of them 22 s.
    private const int MostBracketsInBrackets = 8;

    private const string RaisedSigns = "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻";
    private const string LoweredSigns = "₀₁₂₃₄₅₆₇₈₉₊₋";
    private const string PlainSigns = "0123456789+-";

    // CSharpMath reads the character table of its font wrongly for these: ² would become ≤ and ½ would become Ω.
    private const string MisreadSigns = "\u00AD²³¹¼½¾";

    // What AIs write often and CSharpMath does not know, with what comes closest.
    private static readonly Dictionary<string, string> Known = new()
    {
        ["dfrac"] = @"\frac", ["tfrac"] = @"\frac", ["cfrac"] = @"\frac",
        ["textbf"] = @"\text", ["textit"] = @"\text", ["textrm"] = @"\text", ["mbox"] = @"\text",
        ["boldsymbol"] = @"\mathbf", ["bm"] = @"\mathbf",
        ["implies"] = @"\Rightarrow", ["xrightarrow"] = @"\rightarrow^", ["overrightarrow"] = @"\vec",
        ["lvert"] = "|", ["rvert"] = "|",
        ["boxed"] = "", ["nonumber"] = "", ["notag"] = "",
        ["big"] = "", ["bigl"] = "", ["bigr"] = "", ["Big"] = "", ["Bigl"] = "", ["Bigr"] = "",
        ["bigg"] = "", ["biggl"] = "", ["biggr"] = "", ["Bigg"] = "", ["Biggl"] = "", ["Biggr"] = "",
    };

    private static readonly Typography.OpenFont.Typeface MathFont = new Fonts([], 1).MathTypeface;

    private readonly string _latex;

    public FormulaInk(string latex, double size)
    {
        _latex = Clean(latex);
        FontSize = (float)size;
        DisplayErrorInline = false;
        IsTypeset = Typeset();
    }

    /// <summary>False for broken or unknown LaTeX, for signs the font lacks such as Hindi, and for nothing at all.</summary>
    public bool IsTypeset { get; }

    /// <summary>What to write by hand when it is not typeset. What it cannot say in signs stays as it came.</summary>
    public string AsText
    {
        get
        {
            var text = Repeat(_latex, t => Worded().Replace(t, "$2"));
            text = AboveArrow().Replace(text, "$1 ($2) ");
            text = Raised().Replace(text, m => Small(m, RaisedSigns));
            text = LoweredWord().Replace(Lowered().Replace(text, m => Small(m, LoweredSigns)), "_$1");
            text = Repeat(text, t => Root().Replace(Fraction().Replace(t, m => $"{Part(m.Groups[1])} / {Part(m.Groups[2])}"), m => $"√{Part(m.Groups[1])}"));
            text = Bracket().Replace(text, "");
            text = Escaped().Replace(Space().Replace(text, " "), "$1");
            text = Command().Replace(text, m => LaTeXSettings.AtomForCommand(m.Value)?.Nucleus is { Length: > 0 } sign ? sign : m.Value);
            return Spaces().Replace(text, " ").Trim();

            static string Part(Group of) => of.Value.Trim() is var part && part.Any(c => c is ' ' or '+' or '-') ? $"({part})" : part;

            static string Small(Match m, string signs) => string.Concat(m.Groups["count"].Value.Select(c => signs[PlainSigns.IndexOf(c)]));
        }
    }

    /// <summary>Its outline, with the start of its baseline at 0, 0. Only for one that <see cref="IsTypeset"/>.</summary>
    public ID2D1PathGeometry Shape(ID2D1Factory shapes)
    {
        var shape = shapes.CreatePathGeometry();
        try
        {
            using var sink = shape.Open();

            // Letters, lines and the parts of large brackets overlap.
            sink.SetFillMode(FillMode.Winding);
            Draw(new Outline(sink), 0, 0);
            sink.Close();
            return shape;
        }
        catch
        {
            shape.Dispose();
            throw;
        }
    }

    /// <summary>
    /// AIs put dollars around a formula, write chemistry for a LaTeX package that is not here, and mix signs such as ²
    /// into it.
    /// </summary>
    internal static string Clean(string latex)
    {
        var text = latex.Trim();
        foreach (var (open, close) in new[] { ("$$", "$$"), ("$", "$"), (@"\(", @"\)"), (@"\[", @"\]") })
        {
            if (text.Length > open.Length + close.Length && text.StartsWith(open, StringComparison.Ordinal) && text.EndsWith(close, StringComparison.Ordinal))
            {
                text = text[open.Length..^close.Length].Trim();
                break;
            }
        }

        text = Chemistry().Replace(text, m => $@"\mathrm{{{Chemical(m.Groups[1].Value)}}}");
        text = Command().Replace(text, m => Known.TryGetValue(m.Value[1..], out var other) ? other : m.Value);
        text = Percent().Replace(Aligned().Replace(Equation().Replace(text, ""), "$1{aligned}"), @"\%");

        // Raised and lowered signs are not allowed inside words, so those end before one and go on after it.
        text = Words().Replace(text, m => WithoutSigns(m.Value, "}", @"\text{"));
        return WithoutSigns(text, "", "");
    }

    public override ICanvas WrapCanvas(Outline canvas) => canvas;

    public override Color UnwrapColor(Color color) => color;

    public override Color WrapColor(Color color) => color;

    private static string WithoutSigns(string text, string before, string after)
    {
        text = RaisedRun().Replace(text, m => $"{before}^{{{Plain(m.Value, RaisedSigns)}}}{after}");
        text = LoweredRun().Replace(text, m => $"{before}_{{{Plain(m.Value, LoweredSigns)}}}{after}");
        return PartOfOne().Replace(text, m => $@"{before}\frac{{{(m.Value == "¾" ? 3 : 1)}}}{{{(m.Value == "½" ? 2 : 4)}}}{after}");

        static string Plain(string text, string signs) => string.Concat(text.Select(c => PlainSigns[signs.IndexOf(c)]));
    }

    private static string Chemical(string text)
    {
        text = ArrowWithWords().Replace(text, @"\rightarrow^{\text{$1}}").Replace("<=>", @"\rightleftharpoons", StringComparison.Ordinal).Replace("->", @"\rightarrow", StringComparison.Ordinal);
        text = Count().Replace(text, "_{$1}");
        return Charge().Replace(text, "^{${charge}}");
    }

    private static string Repeat(string text, Func<string, string> change)
    {
        while (change(text) is var changed && changed != text)
        {
            text = changed;
        }

        return text;
    }

    private bool Typeset()
    {
        if (_latex.Length is 0 or > LongestTypeset || IsDeep(_latex) || !_latex.EnumerateRunes().All(HasSign))
        {
            return false;
        }

        try
        {
            LaTeX = _latex;
            return ErrorMessage is null && Measure(float.NaN) is { Width: > 0 };
        }
        catch (Exception)
        {
            // Whatever it stumbles over, a formula can always be written as text.
            return false;
        }
    }

    /// <summary>
    /// The parser calls itself for what is inside, and nothing can catch a full stack. Many commands need no brace for
    /// that, such as \sqrt\sqrt, \frac1\frac1 or x\over x\over. Where one of those ends only the parser knows, so all of
    /// them count, and nothing counts against them.
    /// </summary>
    private static bool IsDeep(string latex)
    {
        var (depth, nesting, brackets) = (0, 0, 0);
        foreach (Match step in Step().Matches(latex))
        {
            switch (step.Value)
            {
                case "{":
                    depth++;
                    break;
                case "}":
                    depth = Math.Max(0, depth - 1);
                    break;
                case @"\right" or @"\end":
                    brackets = Math.Max(0, brackets - 1);
                    break;
                case @"\left":
                    brackets++;
                    nesting++;
                    break;
                case @"\begin":
                    brackets++;
                    nesting += 2;
                    break;
                case "^" or "_":
                    nesting++;
                    break;
                case var command when char.IsAsciiLetter(command[1]) && LaTeXSettings.AtomForCommand(command) is null or Accent:
                    nesting++;
                    break;
                default:
                    // Only a sign, or a brace that is written and holds nothing.
                    break;
            }

            if (depth > DeepestTypeset || nesting > MostNesting || brackets > MostBracketsInBrackets)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasSign(Rune sign) =>
        sign.IsAscii || Rune.IsWhiteSpace(sign)
        || (!Rune.IsControl(sign) && !MisreadSigns.Contains(sign.ToString(), StringComparison.Ordinal) && MathFont.GetGlyphIndex(sign.Value) != 0);

    // In all of these [0-9] and not \d, which also finds the digits of Hindi.
    [GeneratedRegex("[⁰¹²³⁴-⁹⁺⁻]+")]
    private static partial Regex RaisedRun();

    [GeneratedRegex("[₀-₉₊₋]+")]
    private static partial Regex LoweredRun();

    [GeneratedRegex("[¼½¾]")]
    private static partial Regex PartOfOne();

    [GeneratedRegex(@"\\text\s*\{[^{}]*\}")]
    private static partial Regex Words();

    [GeneratedRegex(@"(?<!\\)%")]
    private static partial Regex Percent();

    [GeneratedRegex(@"(\\(?:begin|end))\{(?:align|gather)\*?\}")]
    private static partial Regex Aligned();

    [GeneratedRegex(@"\\(?:begin|end)\{equation\*?\}")]
    private static partial Regex Equation();

    [GeneratedRegex(@"->\[([^\[\]{}]*)\]")]
    private static partial Regex ArrowWithWords();

    [GeneratedRegex(@"(\\rightarrow)\^\{([^{}]*)\}")]
    private static partial Regex AboveArrow();

    [GeneratedRegex(@"_\{([^{}]*)\}")]
    private static partial Regex LoweredWord();

    [GeneratedRegex(@"\\([%$#&_])")]
    private static partial Regex Escaped();

    [GeneratedRegex(@"\\ce\s*\{((?:[^{}]|\{[^{}]*\})*)\}")]
    private static partial Regex Chemistry();

    [GeneratedRegex(@"(?<=[A-Za-z)\]])([0-9]+)")]
    private static partial Regex Count();

    /// <summary>A plus or minus right behind a sign, which is not one between two substances.</summary>
    [GeneratedRegex(@"\^(?<charge>[0-9]*[+-])|(?<=[A-Za-z)}])(?<charge>[+-])(?=\s|$)")]
    private static partial Regex Charge();

    [GeneratedRegex(@"\\(text|mathrm|mathbf|mathit|mathsf|operatorname)\s*\{([^{}]*)\}")]
    private static partial Regex Worded();

    [GeneratedRegex(@"\^(?:\{(?<count>[0-9+-]+)\}|(?<count>[0-9]))")]
    private static partial Regex Raised();

    [GeneratedRegex(@"_(?:\{(?<count>[0-9+-]+)\}|(?<count>[0-9]))")]
    private static partial Regex Lowered();

    [GeneratedRegex(@"\\[dt]?frac\s*\{([^{}]*)\}\s*\{([^{}]*)\}")]
    private static partial Regex Fraction();

    [GeneratedRegex(@"\\sqrt\s*\{([^{}]*)\}")]
    private static partial Regex Root();

    [GeneratedRegex(@"\\(?:left|right)(?![A-Za-z])")]
    private static partial Regex Bracket();

    [GeneratedRegex(@"\\(?:[,;:! ]|quad|qquad)|~")]
    private static partial Regex Space();

    [GeneratedRegex(@"\\[A-Za-z]+")]
    private static partial Regex Command();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>\{ and \} are signs, not braces. x^x^x goes no deeper, but ^^^x and ^\,^\,x do.</summary>
    [GeneratedRegex(@"[{}]|[\^_](?!\s*[A-Za-z0-9{])|\\(?:[A-Za-z]+|[^A-Za-z])")]
    private static partial Regex Step();

    /// <summary>Takes what CSharpMath draws and keeps only its outlines. It counts upwards, Direct2D downwards.</summary>
    internal sealed class Outline(ID2D1GeometrySink sink) : ICanvas
    {
        private readonly ID2D1GeometrySink _sink = sink;
        private readonly Stack<Matrix3x2> _saved = new();
        private Matrix3x2 _place = Matrix3x2.Identity;

        public float Width => 0;

        public float Height => 0;

        // Every formula has the one colour of its chalk.
        public Color DefaultColor { get; set; }

        public Color? CurrentColor { get; set; }

        public PaintStyle CurrentStyle { get; set; }

        public void Save() => _saved.Push(_place);

        public void Restore() => _place = _saved.Pop();

        public void Translate(float dx, float dy) => _place = Matrix3x2.CreateTranslation(dx, dy) * _place;

        public void Scale(float sx, float sy) => _place = Matrix3x2.CreateScale(sx, sy) * _place;

        public CSharpMathPath StartNewPath() => new Contours(this);

        /// <summary>It turns the same way round as the letters, so that both stay filled where they meet.</summary>
        public void DrawLine(float x1, float y1, float x2, float y2, float lineThickness)
        {
            var along = new Vector2(x2 - x1, y2 - y1);
            if (along.LengthSquared() == 0)
            {
                return;
            }

            var side = Vector2.Normalize(new(-along.Y, along.X)) * lineThickness / 2;
            var (from, to) = (new Vector2(x1, y1), new Vector2(x2, y2));
            _sink.BeginFigure(At(from - side), FigureBegin.Filled);
            _sink.AddLines([At(to - side), At(to + side), At(from + side)]);
            _sink.EndFigure(FigureEnd.Closed);
        }

        // Only a coloured background would come here. It would hide what is written on it.
        public void FillRect(float left, float top, float width, float height)
        {
        }

        // Only for looking for mistakes in the font.
        public void StrokeRect(float left, float top, float width, float height)
        {
        }

        private Vector2 At(Vector2 point) => Vector2.Transform(point, _place);

        private sealed class Contours(Outline outline) : CSharpMathPath
        {
            private bool _isOpen;

            public override Color? Foreground { get; set; }

            public override void MoveTo(float x0, float y0)
            {
                CloseContour();
                outline._sink.BeginFigure(outline.At(new(x0, y0)), FigureBegin.Filled);
                _isOpen = true;
            }

            public override void LineTo(float x1, float y1) => outline._sink.AddLine(outline.At(new(x1, y1)));

            public override void Curve3(float x1, float y1, float x2, float y2) =>
                outline._sink.AddQuadraticBezier(new() { Point1 = outline.At(new(x1, y1)), Point2 = outline.At(new(x2, y2)) });

            public override void Curve4(float x1, float y1, float x2, float y2, float x3, float y3) =>
                outline._sink.AddBezier(new(outline.At(new(x1, y1)), outline.At(new(x2, y2)), outline.At(new(x3, y3))));

            public override void CloseContour()
            {
                if (_isOpen)
                {
                    outline._sink.EndFigure(FigureEnd.Closed);
                    _isOpen = false;
                }
            }

            public override void Dispose() => CloseContour();
        }
    }
}
