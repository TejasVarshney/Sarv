using Sarv.Core.Geometry;
using Sarv.Windows;

namespace Sarv.Proof.Island;

/// <summary>One picture per state of the island, for a person to look at, put together on one sheet for each scale and background.</summary>
internal static class IslandPictures
{
    /// <summary>A laptop of 1366x768 at 200%: the narrowest island.</summary>
    private const string Small = "small";

    /// <param name="only">One scale, such as "1.25", or "small"; null for all.</param>
    public static int Run(string? only)
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var back = new BackWindow.Remote();
        using var island = new RemoteIsland("--visible-to-capture");
        Thread.Sleep(500);
        string[] names = [.. island.Ask("samples").Split(' '), "problem-Unknown more"];
        var folder = Pictures.Folder("island", only is null ? "*.png" : $"{only}-*.png");
        foreach (var scale in only is null ? ["1", "1.25", "2", Small] : new[] { only })
        {
            island.Ask(scale == Small ? "monitor 1366 768" : $"monitor {monitor.Bounds.Width} {monitor.Bounds.Height}");
            island.Ask($"scale {(scale == Small ? "2" : scale)}");
            foreach (var colour in new[] { "light", "dark" })
            {
                back.Ask($"colour {colour}");
                Thread.Sleep(150);
                var crops = new List<Crop>();
                using (var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m)))
                {
                    foreach (var name in names)
                    {
                        island.Ask($"sample {name.Split(' ')[0]}");
                        if (name.EndsWith(" more", StringComparison.Ordinal))
                        {
                            island.Ask("more");
                        }

                        // The long sentence of two seconds has moved to its last lines then.
                        Thread.Sleep(name == "answer-moving" ? 2100 : 140);
                        var place = island.Where().Place;
                        if ((Pictures.Take(capture, back.Handle, island.Handle, monitor, place, 8) ?? Later(place)) is not { } crop)
                        {
                            report.Check(name, false, "another window was in the way");
                            continue;
                        }

                        crop.Save(Path.Combine(folder, $"{scale}-{colour}-{name}.png"));
                        crops.Add(crop);
                    }
                }

                // Windows shows messages of its own now and then, for some seconds.
                Crop? Later(RectD place)
                {
                    for (var tries = 0; tries < 6; tries++)
                    {
                        Thread.Sleep(1500);
                        using var again = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
                        if (Pictures.Take(again, back.Handle, island.Handle, monitor, place, 8) is { } crop)
                        {
                            return crop;
                        }
                    }

                    return null;
                }

                var sheet = Crop.Sheet(crops, colour == "light" ? BackWindow.Light : BackWindow.Dark);
                sheet.Save(Path.Combine(folder, $"sheet-{scale}-{colour}.png"));
                report.Check($"{scale} {colour}", crops.Count == names.Length, $"{crops.Count} of {names.Length} pictures");
            }
        }

        Report.Info("folder", folder);
        return report.ExitCode;
    }
}
