using Sarv.Core.Geometry;

namespace Sarv.Proof.Pictures;

/// <summary>Windows of made-up programs.</summary>
internal static class AppPictures
{
    private const string Ink = "202124";

    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("toolbar", Toolbar,
            new("How do I print this?", "print"),
            new("Which button makes the text bold?", "bold"),
            new("इसमें picture कैसे insert करूँ?", "insert picture")),

        new("menu", Menu,
            new("How do I turn this into a PDF?", "export as pdf"),
            new("How do I get back to the file I used yesterday?", "open recent"),
            new("यह file बंद कैसे करूँ?", "close")),

        new("settings", SettingsPage,
            new("How do I turn on dark mode?", "dark mode"),
            new("Where can I change the language?", "language"),
            new("Notifications कहाँ से बंद होंगे?", "notifications")),

        new("dialog", Dialog,
            new("What do I click to keep my files?", "cancel"),
            new("How do I stop this question from coming back every time?", "do not ask again"),
            new("कितनी files delete होंगी?", "3 files")),
    ];

    private static void Frame(Canvas c, string title)
    {
        c.Box(0, 0, 1920, 1200, "FFFFFF");
        c.Box(0, 0, 1920, 56, "E8EAED");
        c.Text(24, 12, title, 22, Ink);
        c.Centred(1880, 28, "✕", 22, Ink);
        c.Centred(1820, 28, "▢", 22, Ink);
        c.Centred(1760, 28, "—", 22, Ink);
    }

    private static void Toolbar(Canvas c, Parts p)
    {
        Frame(c, "Letter to the headmaster - Writer");
        c.Box(0, 56, 1920, 90, "F5F6F7", "D5D7DA", 2);
        RectD Button(double x, double w, string shown, params string[] names)
        {
            var box = c.Box(x, 76, w, 50, "FFFFFF", "B8BCC2", 2, 8);
            c.Centred(x + (w / 2), 101, shown, 24, Ink);
            return p.Add(box, names);
        }

        Button(30, 90, "New", "new");
        Button(135, 100, "Open", "open");
        Button(250, 100, "Print", "print", "प्रिंट");
        Button(365, 100, "Undo", "undo");
        foreach (var (x, letter, name, hindi) in new[] { (520, "B", "bold", "बोल्ड"), (566, "I", "italic", "इटैलिक"), (612, "U", "underline", "अंडरलाइन") })
        {
            var small = c.Box(x, 82, 38, 38, "FFFFFF", "B8BCC2", 2, 6);
            c.Centred(x + 19, 101, letter, 24, Ink, bold: letter == "B");
            p.Small(small, name, hindi);
        }

        Button(710, 190, "Insert picture", "insert picture", "picture", "चित्र");
        Button(915, 170, "Insert table", "insert table");
        c.Box(420, 200, 1080, 1000, "FFFFFF", "D5D7DA", 2);
        string[] lines = ["Dear Sir,", "", "I am writing to ask for two days of leave,", "because my sister is getting married on Friday.", "I will finish all my homework before I go.", "", "Yours faithfully,", "Meera"];
        for (var i = 0; i < lines.Length; i++)
        {
            c.Text(500, 270 + (i * 50), lines[i], 28, Ink);
        }
    }

    private static void Menu(Canvas c, Parts p)
    {
        Frame(c, "Science project - Slides");
        c.Box(0, 56, 1920, 48, "F5F6F7");
        c.Box(20, 60, 70, 40, "CFE0FC");
        foreach (var (x, name) in new[] { (34, "File"), (120, "Edit"), (210, "View"), (310, "Insert"), (420, "Slide"), (520, "Help") })
        {
            c.Text(x, 64, name, 24, Ink);
        }

        c.Box(560, 260, 1200, 760, "DDEBDA", "B8BCC2", 2);
        c.Centred(1160, 560, "How volcanoes erupt", 72, "2F5132", bold: true);
        c.Box(20, 104, 430, 510, "FFFFFF", "B8BCC2", 2);
        (string Shown, string Key, string[] Names)[] items =
        [
            ("New", "Ctrl+N", ["new"]), ("Open...", "Ctrl+O", ["open..."]), ("Open recent", "▸", ["open recent", "recent"]), ("Save a copy...", "", ["save a copy"]),
            ("Export as PDF...", "", ["export as pdf", "pdf"]), ("Share...", "", ["share"]), ("Print...", "Ctrl+P", ["print"]), ("Close", "Ctrl+W", ["close", "बंद"]),
        ];
        for (var i = 0; i < items.Length; i++)
        {
            var row = new RectD(20, 112 + (i * 61), 430, 61);
            var text = c.Text(56, row.Y + 14, items[i].Shown, 24, Ink);
            var key = c.Text(340, row.Y + 16, items[i].Key, 20, "777777");
            var both = items[i].Key.Length > 0 ? new RectD(text.X, text.Y, key.Right - text.X, text.Height) : text;
            p.Any([text, text.Inflate(12), row, both, both.Inflate(12)], items[i].Names);
        }
    }

    private static void SettingsPage(Canvas c, Parts p)
    {
        Frame(c, "Settings");
        c.Box(0, 56, 360, 1144, "F3F4F6");
        foreach (var (y, name) in new[] { (110, "General"), (180, "Account"), (250, "Privacy"), (320, "About") })
        {
            if (y == 110)
            {
                c.Box(16, y - 12, 328, 56, "DCE6F9", corner: 10);
            }

            c.Text(48, y, name, 26, Ink);
        }

        c.Text(440, 110, "General", 44, Ink, bold: true);
        void Row(int index, string shown, string about, Func<double, RectD> control, params string[] names)
        {
            var y = 220 + (index * 150);
            c.Box(440, y, 1320, 120, "FFFFFF", "D5D7DA", 2, 12);
            var title = c.Text(480, y + 22, shown, 28, Ink);
            var sub = c.Text(480, y + 66, about, 20, "6B7078");
            var right = control(y);
            var words = new RectD(title.X, title.Y, Math.Max(title.Right, sub.Right) - title.X, sub.Bottom - title.Y);
            p.Any([new(440, y, 1320, 120), right, right.Inflate(12), title, title.Inflate(12), words, words.Inflate(12)], names);
        }

        RectD Switch(double y, bool on)
        {
            var box = c.Box(1640, y + 40, 80, 40, on ? "2F6FDE" : "B8BCC2", corner: 20);
            c.Oval(on ? 1700 : 1660, y + 60, 15, 15, "FFFFFF");
            return box;
        }

        Row(0, "Dark mode", "Use dark colours in all windows", y => Switch(y, false), "dark mode", "dark", "डार्क");
        Row(1, "Language", "Used in menus and messages", y =>
        {
            var box = c.Box(1500, y + 34, 220, 52, "FFFFFF", "B8BCC2", 2, 8);
            c.Text(1520, y + 44, "English  ▾", 24, Ink);
            return box;
        }, "language", "भाषा", "english");
        Row(2, "Notifications", "Show a message when something new arrives", y => Switch(y, true), "notifications", "notification", "नोटिफिकेशन", "सूचना");
        Row(3, "Start with Windows", "Open this program when you sign in", y => Switch(y, true), "start with windows");
        Row(4, "Text size", "Make all text larger or smaller", y =>
        {
            c.Line("B8BCC2", 6, (1500, y + 60), (1720, y + 60));
            c.Oval(1590, y + 60, 14, 14, "2F6FDE");
            return new(1500, y + 46, 220, 28);
        }, "text size");
    }

    private static void Dialog(Canvas c, Parts p)
    {
        Frame(c, "My documents");
        for (var i = 0; i < 9; i++)
        {
            c.Box(60, 110 + (i * 110), 1800, 90, i is 1 or 3 or 4 ? "D6E4FB" : "FFFFFF", "E1E3E6", 2);
            c.Text(100, 138 + (i * 110), $"Homework week {i + 1}.docx", 26, "8A8F96");
        }

        c.Box(590, 390, 760, 390, "FFFFFF", "70757C", 3, 16);
        c.Text(640, 430, "Delete files?", 36, Ink, bold: true);
        var three = c.Text(640, 505, "3 files", 26, Ink);
        var sentence = c.Text(640, 505, "3 files will be deleted from this computer for ever.", 26, Ink);
        p.Any([three, three.Inflate(12), sentence, sentence.Inflate(12)], "3 files", "3", "तीन");
        c.Box(640, 580, 30, 30, "FFFFFF", "70757C", 3, 5);
        var again = c.Text(686, 576, "Do not ask again", 24, Ink);
        var line = new RectD(640, 576, again.Right - 640, 38);
        p.Any([new(640, 580, 30, 30), new RectD(640, 580, 30, 30).Inflate(12), again, again.Inflate(12), line, line.Inflate(12)], "do not ask again", "ask again", "checkbox");
        p.Add(c.Box(890, 680, 200, 60, "F1F3F4", "B8BCC2", 2, 10), "cancel", "keep");
        c.Centred(990, 710, "Cancel", 26, Ink);
        p.Add(c.Box(1110, 680, 200, 60, "D93025", corner: 10), "delete", "डिलीट");
        c.Centred(1210, 710, "Delete", 26, "FFFFFF");
    }
}
