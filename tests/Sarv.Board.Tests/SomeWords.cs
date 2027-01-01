using System.Globalization;

namespace Sarv.Board.Tests;

internal static class SomeWords
{
    public static BoardWords All { get; } = new()
    {
        Title = "Board", Close = "Close", Screen = "Your screen", Boards = "Boards", KeepScreen = "Keep", Pen = "Pen", Undo = "Undo", New = "New", WriteHere = "Write", Drawing = "Drawing", MoreBoards = "More",
        NoBoards = "None yet", CannotOpen = "Cannot be opened", NotKept = "Not kept", Export = "Export", ExportPicture = "Picture", ExportPictureHelp = "One for each page", ExportPdf = "PDF", ExportPdfHelp = "All pages",
        Exported = "Exported", NotExported = "Not exported", NotExportedDiskFull = "Disk full, not exported", NotKeptDiskFull = "Disk full",
        Untitled = at => "Board of " + Day(at), Day = Day,
    };

    private static string Day(DateTimeOffset at) => at.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
}
