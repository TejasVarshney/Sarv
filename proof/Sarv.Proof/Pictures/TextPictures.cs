using Sarv.Core.Geometry;

namespace Sarv.Proof.Pictures;

/// <summary>Pages of text and code. Each sentence or statement has a line of its own, so its place is one rectangle.</summary>
internal static class TextPictures
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("text-english", English,
            new("Which sentence says what the leaf gives off?", "oxygen"),
            new("Where does the text name the green colour of leaves?", "chlorophyll"),
            new("इस page का title क्या है?", "title")),

        new("text-hindi", Hindi,
            new("पानी कितने डिग्री पर उबलता है? वह वाक्य दिखाओ।", "boils"),
            new("Which sentence is about ice?", "ice"),
            new("यह पाठ किस बारे में है?", "title")),

        new("text-mixed", Mixed,
            new("Which line gives the formula?", "formula"),
            new("What is the unit of force in these notes?", "unit"),
            new("इसमें example कौन सी line में है?", "example")),

        new("code-mistake", WrongCode,
            new("Why does this program not run?", "mistake"),
            new("Where is the function called?", "call"),
            new("Loop कहाँ शुरू होता है?", "loop")),

        new("code-right", RightCode,
            new("Which line shows the result on the screen?", "print"),
            new("Where does the program ask the user for something?", "input"),
            new("Temperature को Fahrenheit में कौन सी line बदलती है?", "convert")),
    ];

    private static RectD Page(Canvas c, Parts p, string title, string font, params (string Text, string[] Names)[] lines)
    {
        c.Box(240, 60, 1440, 1080, "FFFFFF", "D5D7DA", 2);
        var heading = p.Small(c.Text(340, 130, title, 52, bold: true), "title", "शीर्षक", "heading", title);
        for (var i = 0; i < lines.Length; i++)
        {
            var place = c.Text(340, 270 + (i * 95), lines[i].Text, 34, font: font);
            if (lines[i].Names.Length > 0)
            {
                p.Small(place, lines[i].Names);
            }
        }

        return heading;
    }

    private static void English(Canvas c, Parts p)
    {
        Page(c, p, "How a leaf makes food", "Georgia",
            ("A leaf takes in carbon dioxide from the air.", ["carbon dioxide"]),
            ("Water comes up to it from the roots.", ["water"]),
            ("Leaves are green because of a pigment called chlorophyll.", ["chlorophyll", "pigment"]),
            ("The pigment catches the light of the sun.", ["light"]),
            ("With this energy the leaf makes sugar, which is its food.", ["sugar"]),
            ("The leaf gives off oxygen, which we breathe.", ["oxygen", "gives off"]),
            ("At night, without light, this work stops.", ["night"]));

        // The word alone is right as well.
        var sentence = p.All.Single(part => part.Names[0] == "chlorophyll");
        var before = c.Text(340, 270 + (2 * 95), "Leaves are green because of a pigment called ", 34, font: "Georgia");
        var all = sentence.Places[0];
        var word = new RectD(before.Right + 9, all.Y, all.Right - before.Right - 18, all.Height);
        p.All[p.All.IndexOf(sentence)] = sentence with { Places = [.. sentence.Places, word, word.Inflate(12)] };
    }

    private static void Hindi(Canvas c, Parts p) => Page(c, p, "पानी के तीन रूप", "Nirmala UI",
        ("पानी हमारे जीवन के लिए बहुत ज़रूरी है।", ["ज़रूरी"]),
        ("ठंड में पानी जमकर बर्फ़ बन जाता है।", ["ice", "बर्फ़", "बर्फ"]),
        ("बर्फ़ शून्य डिग्री सेल्सियस पर पिघलती है।", ["melts", "पिघल"]),
        ("पानी सौ डिग्री सेल्सियस पर उबलता है।", ["boils", "boiling", "उबल", "सौ डिग्री", "100"]),
        ("उबलने पर पानी भाप बनकर हवा में मिल जाता है।", ["steam", "भाप"]),
        ("भाप ठंडी होकर फिर से पानी बन जाती है।", ["condenses"]));

    private static void Mixed(Canvas c, Parts p) => Page(c, p, "Newton का दूसरा नियम", "Segoe UI",
        ("Force लगाने से object की speed बदलती है।", ["speed"]),
        ("Formula: F = m × a", ["formula", "f = m", "f = ma", "सूत्र"]),
        ("यहाँ m का मतलब mass है और a का मतलब acceleration है।", ["mass"]),
        ("Force की unit newton (N) है।", ["unit", "newton (n)", "इकाई"]),
        ("Example: 2 kg पर 3 m/s² के लिए 6 N force चाहिए।", ["example", "उदाहरण", "6 n"]),
        ("Mass ज़्यादा हो तो force भी ज़्यादा चाहिए।", ["more mass"]));

    private static void Code(Canvas c, Parts p, string file, params (string Text, string[] Names)[] lines)
    {
        c.Box(0, 0, 1920, 1200, "1E1F26");
        c.Box(0, 0, 1920, 60, "2B2D36");
        c.Text(30, 14, file, 24, "D8DAE0", font: "Consolas");
        for (var i = 0; i < lines.Length; i++)
        {
            var y = 110 + (i * 58);
            c.Text(40, y, $"{i + 1,2}", 28, "6C7080", font: "Consolas");
            var text = lines[i].Text.TrimStart(' ');
            if (text.Length == 0)
            {
                continue;
            }

            // A Consolas letter is 0.55 of its size wide.
            var place = c.Text(120 + ((lines[i].Text.Length - text.Length) * 15.4), y, text, 28, "E6E8EE", font: "Consolas");
            if (lines[i].Names.Length > 0)
            {
                p.TextIn(place, new(110, y - 4, 1200, 46), lines[i].Names);
            }
        }
    }

    /// <summary>Line 5 compares with one equals sign.</summary>
    private static void WrongCode(Canvas c, Parts p) => Code(c, p, "even.py",
        ("def count_even(numbers):", ["count_even(numbers)", "def"]),
        ("    count = 0", ["count = 0"]),
        ("    for n in numbers:", ["loop", "for n", "for"]),
        ("        # an even number leaves no rest", []),
        ("        if n % 2 = 0:", ["mistake", "error", "wrong", "= 0:", "==", "गलत", "ग़लत", "गलती", "if n"]),
        ("            count = count + 1", ["count + 1"]),
        ("    return count", ["return"]),
        ("", []),
        ("marks = [4, 7, 10, 13, 16]", ["marks ="]),
        ("print(count_even(marks))", ["call", "count_even(marks)", "print"]));

    private static void RightCode(Canvas c, Parts p) => Code(c, p, "temperature.py",
        ("# Turns Celsius into Fahrenheit", []),
        ("", []),
        ("def to_fahrenheit(celsius):", ["def", "function"]),
        ("    result = celsius * 9 / 5 + 32", ["convert", "formula", "9 / 5", "9/5", "conversion", "result ="]),
        ("    return result", ["return"]),
        ("", []),
        ("text = input(\"Temperature in Celsius: \")", ["input", "asks"]),
        ("celsius = float(text)", ["float"]),
        ("answer = to_fahrenheit(celsius)", ["to_fahrenheit(celsius)", "answer ="]),
        ("print(\"That is\", answer, \"Fahrenheit\")", ["print", "shows"]));
}
