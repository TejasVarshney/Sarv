using Sarv.Core.Geometry;

namespace Sarv.Proof.Pictures;

internal static class Diagrams
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("cell", (_, parts) => parts.All.AddRange(PlantCell.Parts.Select(p => new Part(p.Names, p.Places, p.Places[0].Width > 1300))),
            new("Where is the nucleus, and what does it do?", "nucleolus", "nucleus"),
            new("What is the small dark thing inside the nucleus?", "nucleolus"),
            new("हरितलवक कहाँ हैं?", "chloroplast")),

        new("heart", Heart,
            new("Which chamber pumps the blood to the whole body?", "left ventricle"),
            new("Show me the right atrium.", "right atrium"),
            new("Left atrium और left ventricle के बीच का valve कहाँ है?", "left valve")),

        new("circuit", Circuit,
            new("Which part limits the current here?", "resistor"),
            new("Is the switch open or closed?", "switch"),
            new("इसमें बल्ब कौन सा है?", "lamp")),

        new("food-web", FoodWeb,
            new("Which one is the producer?", "grass"),
            new("Who is at the top of this food web?", "hawk"),
            new("मेंढक क्या खाता है?", "grasshopper", "frog")),

        new("water-cycle", WaterCycle,
            new("Where does most of the water evaporate?", "sea"),
            new("Where does the water vapour condense?", "cloud"),
            new("पहाड़ पर गिरा rain water वापस समुद्र तक कैसे जाता है?", "river")),
    ];

    /// <summary>The picture's left is the heart's right side, as in every textbook.</summary>
    private static void Heart(Canvas c, Parts p)
    {
        c.Oval(960, 690, 480, 440, "E9A3A0", "9C3B3B", 8);
        c.Line("C23B3B", 70, (1110, 760), (1010, 330), (1060, 170), (1230, 130), (1400, 200));
        c.Line("5A6FC0", 60, (720, 420), (700, 130));

        var rightAtrium = c.Oval(730, 520, 170, 130, "8C9BE0", "3C4C9C", 6);
        var leftAtrium = c.Oval(1200, 520, 165, 125, "E06A6A", "8E2A2A", 6);
        var rightVentricle = c.Oval(790, 850, 165, 185, "7E8FDB", "3C4C9C", 6);
        var leftVentricle = c.Oval(1150, 850, 175, 200, "D95555", "8E2A2A", 6);
        var rightValve = c.Box(740, 645, 38, 24, "FFE27A", "9A7A10");
        var leftValve = c.Box(1168, 641, 38, 24, "FFE27A", "9A7A10");

        p.Small(leftValve, "left valve", "mitral", "bicuspid", "valve", "वाल्व", "कपाट", "माइट्रल");
        p.Small(rightValve, "right valve", "tricuspid", "ट्राइकस्पिड");
        p.Add(rightAtrium, "right atrium", "right auricle", "दायाँ आलिंद", "दायां आलिंद", "दायाँ अलिंद", "दायां अलिंद");
        p.Add(leftAtrium, "left atrium", "left auricle", "बायाँ आलिंद", "बायां आलिंद", "बायाँ अलिंद", "बायां अलिंद");
        p.Add(rightVentricle, "right ventricle", "दायाँ निलय", "दायां निलय");
        p.Add(leftVentricle, "left ventricle", "बायाँ निलय", "बायां निलय");
    }

    private static void Circuit(Canvas c, Parts p)
    {
        const string Wire = "303030";
        c.Line(Wire, 6, (460, 560), (460, 320), (890, 320));
        c.Line(Wire, 6, (1030, 320), (1460, 320), (1460, 500));
        c.Line(Wire, 6, (1460, 720), (1460, 900), (1050, 900));
        c.Line(Wire, 6, (870, 900), (460, 900), (460, 640));

        c.Line(Wire, 6, (390, 560), (530, 560));
        c.Line(Wire, 14, (425, 590), (495, 590));
        c.Line(Wire, 6, (390, 615), (530, 615));
        c.Line(Wire, 14, (425, 640), (495, 640));
        p.Add(new(390, 556, 140, 92), "battery", "cell", "बैटरी", "सेल");

        p.Add(c.Oval(960, 320, 70, 70, "FFF3B0", Wire, 6), "lamp", "bulb", "बल्ब", "लैंप", "लैम्प");
        c.Line(Wire, 5, (911, 271), (1009, 369));
        c.Line(Wire, 5, (911, 369), (1009, 271));

        c.Line(Wire, 6, (1460, 500), (1420, 518), (1500, 555), (1420, 592), (1500, 629), (1420, 666), (1500, 703), (1460, 720));
        p.Add(new(1420, 500, 80, 220), "resistor", "resistance", "प्रतिरोध", "रेसिस्टर", "रजिस्टर");

        c.Oval(870, 900, 11, 11, Wire);
        c.Oval(1050, 900, 11, 11, Wire);
        c.Line(Wire, 7, (870, 900), (1030, 805));
        p.Any([new(859, 801, 202, 110)], "switch", "स्विच", "कुंजी");
    }

    private static void FoodWeb(Canvas c, Parts p)
    {
        RectD Animal(double x, double y, string colour, string shown, params string[] names)
        {
            var box = c.Box(x, y, 280, 110, colour, "4A4A4A", 4, 18);
            c.Centred(x + 140, y + 55, shown, 36);
            return p.Add(box, names);
        }

        var arrow = "555555";
        c.Arrow(arrow, 5, (820, 960), (520, 850));
        c.Arrow(arrow, 5, (1100, 960), (1400, 850));
        c.Arrow(arrow, 5, (440, 730), (440, 640));
        c.Arrow(arrow, 5, (500, 520), (815, 395));
        c.Arrow(arrow, 5, (960, 310), (960, 200));
        c.Arrow(arrow, 5, (1450, 730), (1050, 200));
        c.Arrow(arrow, 5, (1400, 730), (1040, 425));
        Animal(820, 960, "BFE3A8", "Grass", "grass", "producer", "घास", "उत्पादक");
        Animal(300, 735, "E4EBA4", "Grasshopper", "grasshopper", "टिड्डा", "टिड्डे");
        Animal(1320, 735, "E8DCC8", "Rabbit", "rabbit", "खरगोश");
        Animal(300, 525, "A9DDC0", "Frog", "frog", "मेंढक");
        Animal(820, 315, "D9C6EC", "Snake", "snake", "साँप", "सांप");
        Animal(820, 85, "F2C3A0", "Hawk", "hawk", "top predator", "top consumer", "बाज");
    }

    private static void WaterCycle(Canvas c, Parts p)
    {
        c.Box(0, 0, 1920, 890, "D8ECF8");
        c.Shape("8A9A6B", "5E6B45", 4, (0, 900), (300, 380), (560, 700), (760, 560), (1010, 900));
        c.Box(0, 890, 1010, 310, "A9C27A");
        p.Add(c.Box(1010, 890, 910, 310, "3F8FC4"), "sea", "ocean", "समुद्र", "सागर");
        p.Add(c.Oval(1640, 180, 95, 95, "FFD23F", "E0A800", 6), "sun", "सूर्य", "सूरज");

        c.Oval(330, 230, 120, 75, "FFFFFF");
        c.Oval(450, 190, 130, 90, "FFFFFF");
        c.Oval(580, 235, 120, 70, "FFFFFF");
        p.Add(new(210, 100, 490, 205), "cloud", "condensation", "बादल", "संघनन");
        for (var x = 300; x <= 620; x += 45)
        {
            c.Line("4A8FC9", 5, (x, 325), (x - 25, 395));
        }

        p.Add(new(275, 325, 345, 70), "rain", "precipitation", "बारिश", "वर्षा");
        var river = c.Shape("4FA3D6", null, 0, (540, 690), (580, 690), (700, 860), (860, 930), (1010, 960), (1010, 1030), (820, 1000), (640, 900));
        p.Add(river, "river", "नदी", "runoff");
        c.Arrow("E07A3F", 8, (1500, 860), (1500, 520));
        c.Arrow("E07A3F", 8, (1650, 860), (1650, 520));
        p.Any([new(1480, 520, 190, 340)], "evaporation", "वाष्पीकरण", "vapour", "vapor");
        c.Arrow("888888", 6, (1380, 330), (780, 210));
    }
}
