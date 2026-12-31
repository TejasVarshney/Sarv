using Sarv.Core.Geometry;

namespace Sarv.Proof.Pictures;

internal static class MathsPictures
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("graph", Graph,
            new("Where are the roots of this graph?", "root"),
            new("Where is its lowest point?", "vertex"),
            new("यह graph y-axis को कहाँ काटता है?", "y-intercept")),

        new("triangle", Triangle,
            new("Which number is the length of the longest side?", "hypotenuse"),
            new("At which corner is the smallest angle?", "corner a"),
            new("इसमें समकोण कहाँ है?", "right angle")),

        new("equation", Equation,
            new("In which line is the mistake?", "mistake"),
            new("In which line was the bracket opened?", "bracket"),
            new("आख़िरी answer किस line में है?", "answer")),

        new("table", Table,
            new("Who has the highest marks in maths, and how many?", "92", "rahul", "maths"),
            new("Which column shows the marks in science?", "science"),
            new("सीता के हिंदी में कितने अंक हैं?", "71", "sita")),
    ];

    /// <summary>y = x² - 2x - 3, at 110 pixels for each step.</summary>
    private static void Graph(Canvas c, Parts p)
    {
        const double Step = 110;
        (double X, double Y) At(double x, double y) => (860 + (x * Step), 540 - (y * Step));
        for (var i = -5; i <= 7; i++)
        {
            c.Line("DDDDDD", 2, At(i, -5), At(i, 4));
            if (i != 0)
            {
                c.Centred(At(i, 0).X, At(i, 0).Y + 26, $"{i}", 24, "555555");
            }
        }

        for (var i = -5; i <= 4; i++)
        {
            c.Line("DDDDDD", 2, At(-5, i), At(7, i));
            if (i != 0)
            {
                c.Centred(At(0, i).X - 24, At(0, i).Y, $"{i}", 24, "555555");
            }
        }

        c.Arrow("222222", 4, At(-5, 0), At(7.2, 0));
        c.Arrow("222222", 4, At(0, -5), At(0, 4.3));
        c.Line("1F6FD1", 6, [.. Enumerable.Range(0, 101).Select(i => -1.6 + (i * 0.052)).Select(x => At(x, (x * x) - (2 * x) - 3))]);

        RectD Dot(double x, double y) => c.Oval(At(x, y).X, At(x, y).Y, 11, 11, "D1331F");
        var (left, right, low, start) = (Dot(-1, 0), Dot(3, 0), Dot(1, -4), Dot(0, -3));
        p.Any([left, left.Inflate(12), right, right.Inflate(12)], "root", "x-intercept", "x = -1", "x = 3", "x=-1", "x=3", "मूल", "(-1", "(3,");
        p.Small(low, "vertex", "lowest", "minimum", "(1, -4)", "(1,-4)", "शीर्ष");
        p.Small(start, "y-intercept", "y intercept", "(0, -3)", "(0,-3)", "y-axis", "y = -3");
    }

    private static void Triangle(Canvas c, Parts p)
    {
        c.Shape("EAF2FF", "1D3F77", 7, (360, 900), (1560, 900), (1560, 400));
        p.Small(c.Box(1520, 860, 40, 40, null, "1D3F77", 5), "right angle", "90", "समकोण", "corner b");
        c.Line("1D3F77", 4, [.. Enumerable.Range(0, 11).Select(i => i * 22.6 / 10 * Math.PI / 180).Select(a => (360 + (170 * Math.Cos(a)), 900 - (170 * Math.Sin(a))))]);
        var a = c.Centred(320, 915, "A", 44, bold: true);
        c.Centred(1600, 915, "B", 44, bold: true);
        c.Centred(1600, 380, "C", 44, bold: true);

        // Its letter, the arc in the corner, or both together.
        var arc = new RectD(360, 834, 170, 66);
        p.Any([a, a.Inflate(12), arc, arc.Inflate(12), new(a.X, 834, 530 - a.X, Math.Max(900, a.Bottom) - 834)], "corner a", "smallest", "angle a", "∠a", "vertex a", "सबसे छोटा");
        p.Small(c.Centred(900, 610, "13 cm", 40), "hypotenuse", "13", "longest", "कर्ण");
        p.Small(c.Centred(960, 945, "12 cm", 40), "base", "12", "आधार");
        p.Small(c.Text(1590, 625, "5 cm", 40), "height", "5 cm", "लंब");
    }

    /// <summary>The third line should be 3x = 15.</summary>
    private static void Equation(Canvas c, Parts p)
    {
        c.Text(400, 170, "Solve for x", 44, "555555");
        c.Text(400, 330, "3(x + 2) = 21", 68);
        var opened = c.Text(400, 490, "3x + 6 = 21", 68);
        var wrong = c.Text(400, 650, "3x = 27", 68);
        var last = c.Text(400, 810, "x = 9", 68);
        p.Small(opened, "bracket", "3x + 6", "expand", "distribut", "opened");
        p.Small(wrong, "mistake", "wrong", "error", "3x = 27", "गलत", "ग़लत");
        p.Small(last, "answer", "x = 9", "उत्तर", "जवाब");
    }

    private static void Table(Canvas c, Parts p)
    {
        string[][] rows = [["Name", "Maths", "Science", "Hindi"], ["Asha", "78", "85", "88"], ["Rahul", "92", "74", "65"], ["Sita", "81", "90", "71"], ["Imran", "67", "79", "83"]];
        const double Left = 360, Top = 260, W = 300, H = 120;
        var text = new RectD[5, 4];
        for (var r = 0; r < 5; r++)
        {
            for (var k = 0; k < 4; k++)
            {
                c.Box(Left + (k * W), Top + (r * H), W, H, r == 0 ? "DCE6F5" : "FFFFFF", "7A869A");
                text[r, k] = c.Centred(Left + ((k + 0.5) * W), Top + ((r + 0.5) * H), rows[r][k], 40, bold: r == 0);
            }
        }

        RectD Cell(int r, int k) => new(Left + (k * W), Top + (r * H), W, H);
        RectD Row(int r) => new(Left, Top + (r * H), 4 * W, H);
        RectD Column(int k) => new(Left + (k * W), Top, W, 5 * H);
        RectD Marks(int k) => new(Left + (k * W), Top + H, W, 4 * H);
        void Whole(RectD word, RectD cell, RectD all, RectD? rest, params string[] names) =>
            p.Any([word, word.Inflate(12), cell, all, .. rest is { } r ? [r] : Array.Empty<RectD>()], names);

        p.TextIn(text[2, 1], Cell(2, 1), "92", "highest", "सबसे ज़्यादा", "सबसे अधिक");
        p.TextIn(text[3, 3], Cell(3, 3), "71");
        Whole(text[2, 0], Cell(2, 0), Row(2), null, "rahul", "राहुल");
        Whole(text[3, 0], Cell(3, 0), Row(3), null, "sita", "सीता");
        Whole(text[0, 1], Cell(0, 1), Column(1), Marks(1), "maths", "गणित");
        Whole(text[0, 2], Cell(0, 2), Column(2), Marks(2), "science", "विज्ञान");
        Whole(text[0, 3], Cell(0, 3), Column(3), Marks(3), "hindi", "हिंदी", "हिन्दी");
    }
}
