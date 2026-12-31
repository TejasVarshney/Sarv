using System.Numerics;
using Sarv.Core.Geometry;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace Sarv.Proof;

/// <summary>The test picture: an unlabelled plant cell whose parts are at known places.</summary>
internal static class PlantCell
{
    public const int Width = 1920;
    public const int Height = 1200;

    public static string File => Path.Combine(AppContext.BaseDirectory, "assets", "plant-cell.png");

    /// <param name="Names">Words, in English and Hindi, by which an answer may call the part.</param>
    /// <param name="Places">Where it is. Any one of them is a right answer.</param>
    public sealed record Part(string[] Names, RectD[] Places);

    public static readonly Part[] Parts =
    [
        new(["nucleolus", "न्यूक्लियोलस", "केंद्रिका", "केन्द्रिका"], [Around(610, 480, 45, 45)]),
        new(["nucleus", "केंद्रक", "केन्द्रक", "न्यूक्लियस"], [Around(600, 470, 150, 140)]),
        new(["vacuole", "रिक्तिका", "रसधानी", "वैक्यूल", "वैक्युओल"], [Around(1120, 640, 330, 270)]),
        new(["chloroplast", "हरितलवक", "क्लोरोप्लास्ट"],
            [Around(480, 830, 95, 50), Around(720, 950, 95, 50), Around(1010, 265, 95, 50), Around(1510, 330, 95, 50)]),
        new(["mitochondri", "माइटोकॉन्ड्रिया", "माइटोकांड्रिया", "सूत्रकणिका"], [Around(790, 260, 80, 38), Around(1510, 950, 80, 38)]),
        new(["cell wall", "wall", "कोशिका भित्ति", "भित्ति"], [new(250, 130, 1420, 960)]),
        new(["membrane", "झिल्ली"], [new(275, 155, 1370, 910)]),
        new(["cytoplasm", "कोशिकाद्रव्य", "कोशिका द्रव्य"], [new(285, 165, 1350, 890)]),
    ];

    /// <summary>The part a label names, or null. "Nucleolus" comes before "nucleus" in the list, so it is not mistaken for it.</summary>
    public static Part? Named(string label) =>
        Parts.FirstOrDefault(p => p.Names.Any(n => label.Contains(n, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Whether an oval marks the part: it must overlap at least half of what the two cover together, or, for the
    /// thin outer layers, touch their edge.
    /// </summary>
    public static bool Marks(Part part, RectD oval) => part.Places.Any(place =>
    {
        var shared = place.Intersect(oval);
        var (sharedArea, all) = (shared.Width * shared.Height, (place.Width * place.Height) + (oval.Width * oval.Height));
        var isLayer = place.Width > 1300;
        return sharedArea / (all - sharedArea) >= 0.5 || (isLayer && shared.Width > 0 && !Inside(place.Inflate(-60), oval));
    });

    private static bool Inside(RectD outer, RectD inner) =>
        inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;

    public static void Draw(ID2D1DeviceContext context)
    {
        Rounded(context, new(250, 130, 1420, 960), 90, new(0.36f, 0.55f, 0.24f, 1), new(0.60f, 0.78f, 0.42f, 1), 10);
        Rounded(context, new(280, 160, 1360, 900), 70, new(0.75f, 0.62f, 0.25f, 1), new(0.90f, 0.96f, 0.80f, 1), 6);

        Oval(context, Around(1120, 640, 330, 270), new(0.30f, 0.52f, 0.74f, 1), new(0.70f, 0.86f, 0.96f, 1), 6);

        Oval(context, Around(600, 470, 150, 140), new(0.42f, 0.25f, 0.55f, 1), new(0.76f, 0.62f, 0.86f, 1), 7);
        Oval(context, Around(610, 480, 45, 45), new(0.30f, 0.14f, 0.42f, 1), new(0.48f, 0.28f, 0.62f, 1), 4);

        foreach (var place in Parts[3].Places)
        {
            Oval(context, place, new(0.10f, 0.38f, 0.14f, 1), new(0.30f, 0.66f, 0.30f, 1), 5);
            using var grana = context.CreateSolidColorBrush(new Color4(0.12f, 0.45f, 0.16f, 1));
            for (var i = -2; i <= 2; i++)
            {
                var x = (float)(place.X + (place.Width / 2) + (i * 32));
                var y = (float)(place.Y + (place.Height / 2));
                context.DrawLine(new Vector2(x, y - 20), new Vector2(x, y + 20), grana, 14);
            }
        }

        foreach (var place in Parts[4].Places)
        {
            Oval(context, place, new(0.62f, 0.24f, 0.10f, 1), new(0.95f, 0.62f, 0.38f, 1), 5);
            using var folds = context.CreateSolidColorBrush(new Color4(0.70f, 0.30f, 0.14f, 1));
            for (var i = -4; i < 4; i++)
            {
                var x = (float)(place.X + (place.Width / 2) + (i * 16));
                var y = (float)(place.Y + (place.Height / 2));
                context.DrawLine(new Vector2(x, y + (i % 2 == 0 ? 18 : -18)), new Vector2(x + 16, y + (i % 2 == 0 ? -18 : 18)), folds, 4);
            }
        }
    }

    private static RectD Around(double x, double y, double rx, double ry) => new(x - rx, y - ry, rx * 2, ry * 2);

    private static void Oval(ID2D1DeviceContext context, RectD place, Color4 edge, Color4 inside, float width)
    {
        using var line = context.CreateSolidColorBrush(edge);
        using var fill = context.CreateSolidColorBrush(inside);
        var oval = new Ellipse(
            new((float)(place.X + (place.Width / 2)), (float)(place.Y + (place.Height / 2))), (float)place.Width / 2, (float)place.Height / 2);
        context.FillEllipse(oval, fill);
        context.DrawEllipse(oval, line, width);
    }

    private static void Rounded(ID2D1DeviceContext context, RectD place, float corner, Color4 edge, Color4 inside, float width)
    {
        using var line = context.CreateSolidColorBrush(edge);
        using var fill = context.CreateSolidColorBrush(inside);
        var shape = new RoundedRectangle(new System.Drawing.RectangleF((float)place.X, (float)place.Y, (float)place.Width, (float)place.Height), corner, corner);
        context.FillRoundedRectangle(shape, fill);
        context.DrawRoundedRectangle(shape, line, width);
    }
}
