using System.Globalization;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using Box = Sarv.Core.Script.Box;

namespace Sarv.Proof;

/// <summary>Shows every kind of block for a person to judge. Uses the graphics card, but not the screen.</summary>
internal static class BlocksProof
{
    private const double DotsApart = 28;
    private static readonly SizeD Page = new(1904, 1040);
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(1);

    /// <summary>One block of every kind, and the last one by a student.</summary>
    public static readonly ScriptCommand[] Contents =
    [
        new BoardText(BoardTextKind.Heading, "Photosynthesis"),
        new BoardText(BoardTextKind.Note, "Plants make their own food from light, water and air"),
        new BoardText(BoardTextKind.Note, "पौधे सूर्य के प्रकाश से अपना भोजन बनाते हैं और ऑक्सीजन छोड़ते हैं"),
        new BoardText(BoardTextKind.Fact, "One large tree gives enough oxygen for four people"),
        new Definition("Chlorophyll", "The green colour in a leaf that catches the light"),
        new Definition("प्रकाश संश्लेषण", "प्रकाश की मदद से भोजन बनाना"),
        new Formula(@"6\,\text{CO}_2 + 6\,\text{H}_2\text{O} \rightarrow \text{C}_6\text{H}_{12}\text{O}_6 + 6\,\text{O}_2", "light gives the energy"),
        new Steps(["Light falls on the leaf", "Water is split, and oxygen leaves through tiny openings", "कार्बन डाइऑक्साइड से शर्करा बनती है"]),
        new Table(["Part", "Job", "भाग"],
            [["Nucleus", "Holds the plan for the whole cell", "केंद्रक"], ["Chloroplast", "Makes sugar", "हरितलवक"], ["Cell wall", "Keeps its shape", "कोशिका भित्ति"]]),
        new Formula(@"x = \frac{-b \pm \sqrt{b^2-4ac}}{2a}", null),
        new Sketch(420, 260,
        [
            new Box(new(20, 30, 300, 200), false, "Cell wall", null),
            new Circle(new(110, 130), 42, 38, "Nucleus", null),
            new Circle(new(230, 160), 60, 45, "रिक्तिका", null),
            new PointedLabel("Membrane", new(335, 60), new(318, 120)),
            new Polyline(PolylineKind.Arrow, [new(400, 235), new(325, 200)], false, "H₂O"),
        ]),
        new Picture("Plant cell", "A plant cell, पादप कोशिका"),
        new BoardText(BoardTextKind.Note, "Why is it bigger than ours?"),
    ];

    /// <summary>The dark board above the light one.</summary>
    public static int ToFile(string path)
    {
        var png = File.ReadAllBytes(PlantCell.File);
        var blocks = Contents.Select((content, i) => new BoardBlock($"b{i + 1}", default, i == Contents.Length - 1 ? Writer.Student : Writer.Teacher, content)
        {
            Picture = content is Picture ? new(png, PlantCell.Width, PlantCell.Height, "Sarv, CC0 1.0", null) : null,
        }).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        PictureFile.Save(path, (int)Page.Width, (int)Page.Height * 2, context =>
        {
            Draw(context, blocks, Chalk.Dark, Page);
            Draw(context, blocks, Chalk.Light, Page, top: Page.Height);
        });
        return 0;
    }

    /// <summary>Draws a board as the app shows it, with its columns in the middle. Gives the number of pages that it fills.</summary>
    /// <param name="pages">How many of them to draw.</param>
    internal static int Draw(
        ID2D1DeviceContext context, IReadOnlyList<BoardBlock> blocks, Chalk chalk, SizeD page, int pages = 1, double top = 0)
    {
        var (height, left) = (page.Height * pages, ((page.Width - BoardLayout.ColumnsWidth(page)) / 2) - BoardLayout.Margin);
        using var maker = new BlockMaker(context, chalk);
        var inks = blocks.ToDictionary(b => b.Id, b => maker.Make(b, BoardLayout.Column, page.Height - (2 * BoardLayout.Margin)));
        var places = BoardLayout.Place(blocks, b => inks[b.Id].Size, page);
        using (var board = context.CreateSolidColorBrush(Colour(chalk.Board)))
        {
            context.FillRectangle(new Rect(0, (float)top, (float)page.Width, (float)height), board);
        }

        using (var dot = context.CreateSolidColorBrush(Colour(chalk.Dot)))
        {
            for (var y = DotsApart / 2; y < height; y += DotsApart)
            {
                for (var x = DotsApart / 2; x < page.Width; x += DotsApart)
                {
                    context.FillEllipse(new Ellipse(new((float)x, (float)(top + y)), 1.3f, 1.3f), dot);
                }
            }
        }

        foreach (var (id, ink) in inks)
        {
            ink.Draw(context, new(places[id].X + left, places[id].Y + top), Later, 1);
            ink.Dispose();
        }

        return (int)Math.Ceiling(places.Values.Max(p => p.Bottom) / page.Height);
    }

    private static Color4 Colour(string text)
    {
        float Part(int at) => byte.Parse(text.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
        return new(Part(1), Part(3), Part(5), 1);
    }
}
