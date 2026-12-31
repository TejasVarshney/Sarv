using System.Diagnostics;
using System.Globalization;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Shell.Logic;

/// <param name="Path">The first picture; null when nothing was saved.</param>
/// <param name="Message">What to tell the student.</param>
internal sealed record Saved(string? Path, string Message);

/// <summary>
/// Writes a drawing as one file that Sarv can open again and one picture for each page. All of them appear under their
/// names at the very end, so that whatever goes wrong before leaves nothing.
/// </summary>
/// <param name="create">Makes a new file. Tests let it fail.</param>
internal sealed class Saving(string folder, Func<string, Stream>? create = null)
{
    private const int DiskFull = unchecked((int)0x80070070), HandleDiskFull = unchecked((int)0x80070027);

    /// <summary>Takes fresh pictures of the monitors that show drawings, and writes it all.</summary>
    /// <param name="draw">Puts the drawings of a page on its picture, for this scaling, and gives a PNG.</param>
    public async Task<Saved> SaveAsync(IReadOnlyList<DrawnItem> items, IReadOnlyList<MonitorInfo> monitors, IScreenReader screen,
        DateTimeOffset at, Func<SavedPage, double, byte[]> draw)
    {
        try
        {
            var fresh = new List<ScreenPicture>();
            foreach (var monitor in monitors.Where(m => items.Any(i => i.IsInSight && IsOn(i, m))))
            {
                fresh.Add(await screen.TakeAsync(monitor, default));
            }

            var drawing = await SavedDrawing.FromAsync(items, fresh, at);
            var scales = new Dictionary<byte[], double>(ReferenceEqualityComparer.Instance);
            foreach (var picture in fresh.Concat(items.Select(i => i.Picture)))
            {
                scales[await picture.FullPng] = picture.Monitor.Scale;
            }

            return await Task.Run(() => Write(drawing, page => draw(page, scales[page.Png])));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"The screen could not be saved: {e}");
            return new(null, Texts.Get(Text.SaveFailed));
        }

        static bool IsOn(DrawnItem item, MonitorInfo monitor) => item.Command.Area() is { } area
            && monitor.Bounds.Contains(new(area.X + (area.Width / 2), area.Y + (area.Height / 2)));
    }

    /// <param name="picture">Gives a page as PNG with its drawings on it.</param>
    public Saved Write(SavedDrawing drawing, Func<SavedPage, byte[]> picture)
    {
        var files = new List<(string Unfinished, string Final)>();
        try
        {
            Directory.CreateDirectory(folder);
            var name = FreeName(drawing.SavedAt);
            for (var i = 0; i < drawing.Pages.Count; i++)
            {
                var png = picture(drawing.Pages[i]);
                Put(i == 0 ? $"{name}.png" : $"{name}-{i + 1}.png", to => to.Write(png));
            }

            Put($"{name}.sarv", to => SavedDrawingFile.Write(to, drawing));
            foreach (var (unfinished, final) in files)
            {
                File.Move(unfinished, final);
            }

            return new(files[0].Final, Texts.Get(Text.Saved));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            foreach (var (unfinished, final) in files)
            {
                Remove(unfinished);
                Remove(final);
            }

            Trace.TraceWarning($"A drawing could not be saved: {e}");
            return new(null, Texts.Get(e.HResult is DiskFull or HandleDiskFull ? Text.SaveDiskFull : Text.SaveFailed));
        }

        void Put(string name, Action<Stream> write)
        {
            var final = Path.Combine(folder, name);
            files.Add((final + ".part", final));
            using var to = (create ?? File.Create)(final + ".part");
            write(to);
        }
    }

    private string FreeName(DateTimeOffset at)
    {
        var name = at.ToLocalTime().ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture);
        var free = name;
        for (var i = 2; File.Exists(Path.Combine(folder, free + ".sarv")) || File.Exists(Path.Combine(folder, free + ".png")); i++)
        {
            free = $"{name} ({i})";
        }

        return free;
    }

    private static void Remove(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"An unfinished file could not be removed: {e}");
        }
    }
}
