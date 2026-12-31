using Sarv.Core.Geometry;

namespace Sarv.Proof.Pictures;

internal static class MapsAndCharts
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("chart", Chart,
            new("In which month did it rain the most?", "july"),
            new("In what unit is the rain measured?", "unit"),
            new("सबसे कम बारिश किस महीने में हुई?", "march")),

        new("map", Map,
            new("Which town is the capital?", "capital"),
            new("Is there a lake on this island?", "lake"),
            new("नदी समुद्र में कहाँ मिलती है?", "mouth", "river")),
    ];

    private static void Chart(Canvas c, Parts p)
    {
        c.Text(300, 70, "Rain in our town", 46, bold: true);
        c.Line("333333", 4, (300, 200), (300, 1000), (1700, 1000));
        p.Small(c.Text(220, 140, "mm of rain", 28, "555555"), "unit", "mm", "मिलीमीटर", "मिमी");
        for (var v = 100; v <= 400; v += 100)
        {
            c.Line("DDDDDD", 2, (302, 1000 - (v * 1.9)), (1700, 1000 - (v * 1.9)));
            c.Centred(258, 1000 - (v * 1.9), $"{v}", 26, "555555");
        }

        (string Month, double Rain, string[] Names)[] months =
        [
            ("Mar", 18, ["march", "mar", "lowest", "least", "मार्च"]), ("Apr", 45, ["april", "अप्रैल"]), ("May", 90, ["may", "मई"]), ("Jun", 260, ["june", "जून"]),
            ("Jul", 390, ["july", "jul", "highest", "most", "जुलाई"]), ("Aug", 330, ["august", "अगस्त"]), ("Sep", 170, ["september", "सितंबर"]),
        ];
        for (var i = 0; i < months.Length; i++)
        {
            var (month, rain, names) = months[i];
            var x = 380 + (i * 190);
            var bar = c.Box(x, 1000 - (rain * 1.9), 110, rain * 1.9, "3F8FC4");
            var text = c.Centred(x + 55, 1035, month, 30);
            var both = new RectD(x, bar.Y, 110, text.Bottom - bar.Y);
            p.Any([bar, bar.Inflate(12), text, text.Inflate(12), both, both.Inflate(12)], names);
        }
    }

    private static void Map(Canvas c, Parts p)
    {
        c.Box(0, 0, 1920, 1200, "A8D3EA");
        c.Shape("DCE6B8", "8C9A5C", 5, (420, 300), (700, 170), (1080, 210), (1400, 160), (1600, 380), (1540, 640), (1620, 860), (1300, 1040), (960, 980), (640, 1060), (400, 860), (460, 600));
        c.Shape("B9A27A", "7D6A45", 3, (1180, 420), (1260, 270), (1340, 420));
        c.Shape("B9A27A", "7D6A45", 3, (1280, 440), (1370, 300), (1460, 440));
        p.Add(new(1180, 270, 280, 170), "mountains", "mountain", "पहाड़");
        p.Add(c.Oval(800, 420, 130, 75, "5AA9D6", "2F78A3", 4), "lake", "झील");
        var river = c.Line("5AA9D6", 14, (880, 480), (960, 600), (930, 720), (1010, 850), (1000, 985));
        p.Add(river, "river", "नदी");
        p.Any([new(960, 945, 80, 80), new(930, 915, 140, 140)], "mouth", "मुहाना", "मिलती", "meets");

        void Town(double x, double y, string name, bool isCapital, params string[] names)
        {
            var dot = isCapital ? c.Oval(x, y, 14, 14, "D1331F", "FFFFFF", 4) : c.Oval(x, y, 9, 9, "333333");
            var text = c.Text(x + 24, y - 22, name, 30, bold: isCapital);
            var both = new RectD(dot.X, Math.Min(dot.Y, text.Y), text.Right - dot.X, Math.Max(dot.Bottom, text.Bottom) - Math.Min(dot.Y, text.Y));
            p.Any([dot, dot.Inflate(12), text, text.Inflate(12), both, both.Inflate(12)], names);
        }

        Town(1130, 690, "Maripur", true, "capital", "maripur", "राजधानी");
        Town(600, 720, "Selton", false, "selton");
        Town(1400, 820, "Port Dara", false, "port dara", "dara");
        Town(620, 300, "Nivale", false, "nivale");
        c.Oval(1480, 1110, 14, 14, "D1331F", "FFFFFF", 4);
        c.Text(1510, 1088, "Capital", 28);
        c.Oval(1690, 1110, 9, 9, "333333");
        c.Text(1712, 1088, "Town", 28);
    }
}
