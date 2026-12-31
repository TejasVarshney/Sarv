using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Windows;

namespace Sarv.Proof;

/// <summary>The picture of a plant cell that live questions are asked about, and what keeps every other picture from being sent.</summary>
internal static class OurPicture
{
    public static readonly (string Name, string Text)[] Questions =
    [
        ("q1-english", "What does the nucleus do?"),
        ("q2-hindi", "कोशिका भित्ति क्या काम करती है?"),
        ("q3-mixed", "Chloroplast क्या होता है? Show me where it is."),
        ("q4-english", "Where is the vacuole, and why is it so big?"),
        ("q5-hindi", "माइटोकॉन्ड्रिया कहाँ है और क्या करता है?"),
    ];

    public static string Tools => Path.GetDirectoryName(Environment.GetEnvironmentVariable("SARV_MODELS")!)!;

    /// <summary>Claude Code must see what it would on a student's PC, not the session that may have started this proof.</summary>
    public static void ForgetCallingSession()
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>())
        {
            if (name.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase) || name.StartsWith("ANTHROPIC", StringComparison.OrdinalIgnoreCase))
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }
    }

    /// <summary>The rules for screen commands from docs/script-format.md.</summary>
    public static string Instructions(PixelMap map) => $$"""
        You are a friendly teacher beside a student. You see a picture of their screen, {{map.ImageWidth}}x{{map.ImageHeight}} pixels,
        and answer by speaking and by drawing on it.
        Answer only with JSON objects, one per line, and nothing else around them. No code fences.
        Coordinates are pixels of the picture, from its top left corner.
        {"say":"..."} speaks one short sentence.
        {"circle":[cx,cy,rx,ry],"label":"..."} circles something. rx and ry are half its width and half its height.
        {"box":[x,y,w,h],"label":"..."} outlines a box. {"highlight":[x,y,w,h]} fills one lightly.
        {"underline":[x1,y1,x2,y2]} underlines.
        {"arrow":[[x,y],[x,y]],"label":"..."} points from the first point to the last. {"line":[[x,y],[x,y]]} is a line.
        {"text":"...","at":[x,y]} writes by hand. {"label":"...","at":[x,y],"to":[x,y]} names something from a free place beside it.
        Start with one short say line, then draw at once. Then go on in turns: say, draw. Use at most 8 lines in all.
        Circle things exactly at their edges, and label each circle with the name of the part.
        Speak and write in the language of the question. If it mixes Hindi and English, mix them the same way.
        """;

    /// <summary>
    /// The stored test picture, or null when its parts are no longer where <see cref="PlantCell"/> says. Circles
    /// would then be judged against the wrong places.
    /// </summary>
    public static CapturedFrame? TestPictureFile()
    {
        var now = Path.Combine(Tools, "scratch", "plant-cell-now.png");
        Directory.CreateDirectory(Path.GetDirectoryName(now)!);
        PictureFile.Save(now, PlantCell.Width, PlantCell.Height, PlantCell.Draw);
        var stored = PictureFile.Load(PlantCell.File);
        if (IsOurPicture(stored, PictureFile.Load(now)))
        {
            return stored;
        }

        Console.WriteLine("STOPPED: assets/plant-cell.png is out of date. Run make-picture and build again.");
        return null;
    }

    /// <summary>
    /// The owner's own screen must never reach an AI in this proof. Unless the whole screen shows our test
    /// picture, nothing is sent.
    /// </summary>
    public static bool IsOurPicture(CapturedFrame frame, CapturedFrame expected)
    {
        if (frame.Width != expected.Width || frame.Height != expected.Height)
        {
            return false;
        }

        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                var (a, b) = ((y * frame.Stride) + (x * 4), (y * expected.Stride) + (x * 4));
                for (var c = 0; c < 3; c++)
                {
                    if (Math.Abs(frame.Bgra[a + c] - expected.Bgra[b + c]) > 12)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    /// <summary>The circle in pixels of the 1920x1200 test picture.</summary>
    public static RectD InPicture(Circle c, PixelMap map)
    {
        var (x, y) = ((double)PlantCell.Width / map.ImageWidth, (double)PlantCell.Height / map.ImageHeight);
        return new((c.Center.X - c.Rx) * x, (c.Center.Y - c.Ry) * y, c.Rx * 2 * x, c.Ry * 2 * y);
    }
}
