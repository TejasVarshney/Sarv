using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Sarv.Core.Boards;
using Sarv.Core.Scenes;
using Sarv.Ink;

namespace Sarv.Board;

public enum ExportKind
{
    /// <summary>A PNG for each page.</summary>
    Picture,

    /// <summary>One file with all pages.</summary>
    Pdf,
}

/// <param name="Path">The first file. Null when nothing was exported.</param>
/// <param name="Message">What to tell the student.</param>
public sealed record Exported(string? Path, string Message);

/// <summary>
/// Writes a board as files that other programs open. They appear under their names at the very end, so that whatever goes
/// wrong before leaves nothing, and never in the place of another file.
/// </summary>
/// <param name="folder">It is made when there is something to export.</param>
/// <param name="create">Makes a new file. Tests let it fail.</param>
public sealed class BoardExports(string folder, Func<string, Stream>? create = null)
{
    /// <summary>A page is printed sharply with this many pixels for each unit of the board.</summary>
    private const double Sharp = 2;

    public required BoardWords Words { get; init; }

    /// <summary>Each page is good until the next is asked for. Only tests do it in another way.</summary>
    internal Func<BoardState, Chalk, IEnumerable<PagePicture>> Draw { get; init; } = (board, chalk) => PageMaker.Pages(board, chalk, Sharp, usedUp: true);

    /// <summary>Takes up to some seconds, so it is not for the thread of the windows. It never fails: the message says what is wrong.</summary>
    [SuppressMessage("Design", "CA1031", Justification = "The student is told, and the board stays as it is.")]
    public Exported Write(BoardState board, Chalk chalk, ExportKind kind)
    {
        var files = new List<string>();
        try
        {
            Directory.CreateDirectory(folder);
            if (kind == ExportKind.Pdf)
            {
                List<(byte[], int, int)> pages = [.. Draw(board, chalk).Select(p => (p.Jpeg(), p.Width, p.Height))];
                Put(to => PdfWriter.Write(to, pages));
            }
            else
            {
                foreach (var page in Draw(board, chalk))
                {
                    var png = page.Png();
                    Put(to => to.Write(png));
                }
            }

            var names = FreeNames(FileNames.Of(board, Words), kind == ExportKind.Pdf ? ".pdf" : ".png", files.Count);
            for (var i = 0; i < names.Count; i++)
            {
                File.Move(files[i], names[i]);
                files[i] = names[i];
            }

            return new(files[0], Words.Exported);
        }
        catch (Exception e)
        {
            // Also when memory ran out: what the pages took is free again by now.
            files.ForEach(Remove);

            // The name of the file is the title of the board, and that is nobody's business.
            Trace.TraceWarning($"A board could not be exported: {e.GetType().FullName} {e.HResult:X8}");
            return new(null, FullDisk.IsWhy(e) ? Words.NotExportedDiskFull : Words.NotExported);
        }

        void Put(Action<Stream> write)
        {
            var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ExportMark.Unfinished);
            files.Add(file);
            using var to = (create ?? File.Create)(file);
            write(to);
        }
    }

    /// <summary>"Cells.png" and "Cells-2.png", or "Cells (2).png" and "Cells (2)-2.png" when one of those is there.</summary>
    private List<string> FreeNames(string title, string ending, int count)
    {
        for (var i = 1; ; i++)
        {
            var name = i == 1 ? title : $"{title} ({i})";
            List<string> names = [.. Enumerable.Range(1, count).Select(page => Path.Combine(folder, page == 1 ? name + ending : $"{name}-{page.ToString(CultureInfo.InvariantCulture)}{ending}"))];
            if (!names.Exists(Path.Exists))
            {
                return names;
            }
        }
    }

    private static void Remove(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"An unfinished file could not be removed: {e.GetType().FullName}");
        }
    }
}
