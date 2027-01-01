namespace Sarv.Board;

/// <summary>The texts of the board, in the student's language.</summary>
public sealed record BoardWords
{
    /// <summary>The name of the window in the task switcher.</summary>
    public required string Title { get; init; }

    /// <summary>The name of the close button, for screen readers and as its hint.</summary>
    public required string Close { get; init; }

    /// <summary>What stands below a picture of the screen.</summary>
    public required string Screen { get; init; }

    /// <summary>The button for the list of boards, and the list itself.</summary>
    public required string Boards { get; init; }

    public required string KeepScreen { get; init; }

    public required string Pen { get; init; }

    public required string Undo { get; init; }

    /// <summary>The button for an empty board.</summary>
    public required string New { get; init; }

    /// <summary>The button for writing the board as files, and the choice of how.</summary>
    public required string Export { get; init; }

    public required string ExportPicture { get; init; }

    public required string ExportPictureHelp { get; init; }

    public required string ExportPdf { get; init; }

    public required string ExportPdfHelp { get; init; }

    public required string Exported { get; init; }

    public required string NotExported { get; init; }

    public required string NotExportedDiskFull { get; init; }

    /// <summary>In an empty text box on the board, and its name for screen readers.</summary>
    public required string WriteHere { get; init; }

    /// <summary>In place of a title in the list.</summary>
    public required string Drawing { get; init; }

    public required string MoreBoards { get; init; }

    /// <summary>In place of an empty list.</summary>
    public required string NoBoards { get; init; }

    public required string CannotOpen { get; init; }

    public required string NotKept { get; init; }

    public required string NotKeptDiskFull { get; init; }

    /// <summary>The title of a board without any, which was made then.</summary>
    public required Func<DateTimeOffset, string> Untitled { get; init; }

    /// <summary>A day as the list says it.</summary>
    public required Func<DateTimeOffset, string> Day { get; init; }
}
