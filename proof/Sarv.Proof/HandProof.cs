using System.Diagnostics;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Ink;

namespace Sarv.Proof;

/// <summary>Shows the handwriting for a person to judge, and times it. Uses the graphics card, but not the screen.</summary>
internal static class HandProof
{
    private const int Width = 1400;
    private const int Height = 800;
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(1);

    public static int ToFile(string path)
    {
        ScriptCommand[] commands =
        [
            new WrittenText("H₂O → 2H⁺ + O²⁻,  sin θ,  Δv = a·t,  α β γ λ μ Σ", new(60, 40)),
            new WrittenText("6CO₂ + 6H₂O → C₆H₁₂O₆ + 6O₂,  25 °C ± 2,  a × b ÷ c ≤ √2", new(60, 110)),
            new WrittenText("प्रकाश संश्लेषण: जल (H₂O) + CO₂ → ग्लूकोज़,  कोण θ = 30°", new(60, 180)),
            new WrittenText("The nucleus holds the instructions for the whole cell. केंद्रक पूरी कोशिका को निर्देश देता है, और हर नई कोशिका को उसकी एक प्रति मिलती है।", new(60, 250)),
            new Circle(new(140, 480), 60, 45, "small", null),
            new Circle(new(330, 480), 24, 18, "tiny", null),
            new Circle(new(600, 520), 180, 130, "क्षेत्र", null),
            new Box(new(860, 420, 160, 60), false, "Save →", null),
            new PointedLabel("Mitochondria", new(1080, 380), new(1040, 620)),
            new Polyline(PolylineKind.Arrow, [new(860, 740), new(980, 640), new(1150, 700), new(1300, 600)], false, "ATP"),
            new Underline(new(860, 560), new(1020, 560), null),
        ];
        PictureFile.Save(path, Width, Height, context =>
        {
            using var ink = new InkRenderer(context, new("#FF3B6B", 1.25));
            foreach (var item in commands.Select(Item))
            {
                ink.Draw(item, Later, 1);
            }
        });
        return 0;
    }

    /// <summary>Forty finished drawings with labels, over and over, as on the screen while something else is being drawn.</summary>
    public static int Time()
    {
        const int items = 40, frames = 300;
        var report = new Report();
        var random = new Random(3);
        var scene = Enumerable.Range(0, items).Select(i => Item((i % 4) switch
        {
            0 => (ScriptCommand)new Circle(At(), 60 + random.Next(150), 40 + random.Next(120), "Nucleus केंद्रक", null),
            1 => new Box(new(random.Next(1000), random.Next(500), 200, 150), false, "Cell wall", null),
            2 => new Polyline(PolylineKind.Arrow, [At(), At(), At()], false, "H₂O →"),
            _ => new WrittenText("प्रकाश संश्लेषण makes sugar", At()),
        })).ToList();
        PictureFile.Save(Path.Combine(Path.GetTempPath(), "hand-time.png"), Width, Height, context =>
        {
            using var ink = new InkRenderer(context, new("#FF3B6B", 1.25));
            var times = new List<double>();
            for (var frame = 0; frame < frames; frame++)
            {
                var clock = Stopwatch.StartNew();
                foreach (var item in scene)
                {
                    ink.Draw(item, Later, 1, new Vector2(100, 100));
                }

                context.Flush(out _, out _);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }

            var sorted = times.Skip(1).Order().ToArray();
            report.Check("frame", sorted[(int)(sorted.Length * 0.95)] < 3,
                $"{items} finished drawings: median {sorted[sorted.Length / 2]:F2} ms, 95% {sorted[(int)(sorted.Length * 0.95)]:F2}, longest {sorted[^1]:F2}; the first, which prepares them, {times[0]:F1}");
        });
        return report.ExitCode;

        Pt At() => new(random.Next(Width - 200), random.Next(Height - 100));
    }

    private static SceneItem Item(ScriptCommand command) => new(Guid.NewGuid(), Guid.NewGuid(), command, null);
}
