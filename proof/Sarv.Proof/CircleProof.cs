using Sarv.AI.ClaudeCode;
using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Proof;

/// <summary>
/// How exactly each AI circles things, for two picture sizes. Only the test picture's file is sent; the screen is
/// neither looked at nor drawn on, so everything can run at once.
/// </summary>
internal static class CircleProof
{
    private static readonly string[] Questions =
    [
        "Circle the nucleus.",
        "Circle the nucleolus.",
        "Where is the vacuole? Circle it.",
        "Circle every chloroplast.",
        "सभी माइटोकॉन्ड्रिया पर गोला बनाओ।",
    ];

    private sealed record Found(string Part, bool Right, double Off);

    public static async Task<int> Run(string[] models)
    {
        OurPicture.ForgetCallingSession();
        var connection = new ClaudeCodeConnection(Path.Combine(OurPicture.Tools, "app-data"));
        if (OurPicture.TestPictureFile() is not { } picture)
        {
            return 1;
        }

        var screen = new MonitorInfo("picture", new RectD(0, 0, PlantCell.Width, PlantCell.Height), 1, true);
        var runs =
            from model in models
            from size in new[] { 1568, 1920 }
            select (Model: model, Map: PixelMap.For(screen, size));

        var report = new Report();
        var results = await Task.WhenAll(runs.Select(async run =>
        {
            var image = new AiImage(picture.ToPng(run.Map.ImageWidth, run.Map.ImageHeight), run.Map.ImageWidth, run.Map.ImageHeight);
            var rounds = await Task.WhenAll(Ask(connection, run.Model, run.Map, image), Ask(connection, run.Model, run.Map, image));
            return (run.Model, run.Map, Circles: rounds.SelectMany(r => r).ToList());
        }));

        foreach (var (model, map, circles) in results)
        {
            var right = circles.Count(c => c.Right);
            var off = circles.Select(c => c.Off).Order().ToList();
            report.Check(
                $"{model} {map.ImageWidth}",
                circles.Count > 0 && right >= circles.Count * 0.9,
                $"{right} of {circles.Count} right; centre off by {off.ElementAtOrDefault(off.Count / 2):F0} px (middle), {off.LastOrDefault():F0} px (worst)");
            foreach (var part in circles.GroupBy(c => c.Part))
            {
                Console.WriteLine($"        {part.Key}: {part.Count(c => c.Right)} of {part.Count()}, off by {string.Join(", ", part.Select(c => $"{c.Off:F0}"))}");
            }
        }

        return report.ExitCode;
    }

    private static async Task<List<Found>> Ask(ClaudeCodeConnection connection, string model, PixelMap map, AiImage image)
    {
        var found = new List<Found>();
        await using var conversation = await connection.StartAsync(new(OurPicture.Instructions(map), model), default);
        foreach (var question in Questions)
        {
            var parser = new ScriptParser();
            var commands = new List<ScriptCommand>();
            await foreach (var piece in conversation.SendAsync(new(question, image), default))
            {
                commands.AddRange(parser.Feed(piece));
            }

            commands.AddRange(parser.Complete());
            foreach (var circle in commands.OfType<Circle>())
            {
                if ((circle.Label ?? circle.Target) is { } label && PlantCell.Named(label) is { } part)
                {
                    var oval = OurPicture.InPicture(circle, map);
                    found.Add(new(part.Names[0], PlantCell.Marks(part, oval), part.Places.Min(p => Distance(p, oval))));
                }
            }
        }

        return found;
    }

    private static double Distance(RectD a, RectD b) =>
        Math.Sqrt(Math.Pow(a.X + (a.Width / 2) - b.X - (b.Width / 2), 2) + Math.Pow(a.Y + (a.Height / 2) - b.Y - (b.Height / 2), 2));
}
