using Sarv.Core.Geometry;
using Sarv.Windows;

namespace Sarv.Proof.Island;

/// <summary>One picture per state of the island, for a person to look at, put together on one sheet for each scale and background.</summary>
internal static class IslandPictures
{
    /// <param name="only">One scale, such as "1.25"; null for all three.</param>
    public static int Run(string? only)
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        using var back = new BackWindow.Remote();
        using var island = new RemoteIsland("--visible-to-capture");
        Thread.Sleep(500);
        string[] names = [.. island.Ask("samples").Split(' '), "problem-Unknown more"];
        var folder = Pictures.Folder("island", only is null ? "*.png" : $"{only}-*.png");
        foreach (var scale in only is null ? ["1", "1.25", "2"] : new[] { only })
        {
            island.Ask($"scale {scale}");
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

                        Thread.Sleep(140);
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
