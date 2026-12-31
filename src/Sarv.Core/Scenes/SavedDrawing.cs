using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Core.Scenes;

/// <param name="Commands">In pixels of this page's picture.</param>
public sealed record SavedPage(byte[] Png, int Width, int Height, IReadOnlyList<ScriptCommand> Commands);

/// <summary>What Save keeps: pictures of the screen, each with its drawings.</summary>
public sealed record SavedDrawing(DateTimeOffset SavedAt, IReadOnlyList<SavedPage> Pages)
{
    /// <summary>
    /// Drawings in sight go on the screen as it is now. The others go on the picture they were made on, because what
    /// they belong to is not on the screen.
    /// </summary>
    /// <param name="now">A fresh picture of each monitor that shows drawings.</param>
    public static async Task<SavedDrawing> FromAsync(
        IReadOnlyList<DrawnItem> items, IReadOnlyList<ScreenPicture> now, DateTimeOffset at)
    {
        var fresh = now.Select(p => (Picture: p, Commands: new List<ScriptCommand>())).ToList();
        var old = new List<(ScreenPicture Picture, List<ScriptCommand> Commands)>();
        foreach (var item in items)
        {
            if (item.IsInSight && fresh.Find(f => IsOn(f.Picture.Monitor, item.Command)) is { Commands: { } onFresh })
            {
                onFresh.Add(item.Command);
                continue;
            }

            var made = old.Find(o => ReferenceEquals(o.Picture, item.Picture));
            if (made.Commands is null)
            {
                old.Add(made = (item.Picture, []));
            }

            made.Commands.Add(item.AsMade);
        }

        var pages = new List<SavedPage>();
        foreach (var (picture, commands) in fresh.Concat(old).Where(p => p.Commands.Count > 0))
        {
            var bounds = picture.Monitor.Bounds;
            pages.Add(new(
                await picture.FullPng, (int)bounds.Width, (int)bounds.Height,
                [.. commands.Select(c => c.Moved(new(-bounds.X, -bounds.Y)))]));
        }

        return new(at, pages);
    }

    private static bool IsOn(MonitorInfo monitor, ScriptCommand command) =>
        command.Area() is { } area && monitor.Bounds.Contains(new(area.X + (area.Width / 2), area.Y + (area.Height / 2)));
}
