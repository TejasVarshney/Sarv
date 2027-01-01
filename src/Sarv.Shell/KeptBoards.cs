using Sarv.Board;
using Sarv.Core.Scenes;
using Sarv.Core.Settings;
using Sarv.Overlay;
using Sarv.Shell.Logic;
using Sarv.Windows;

namespace Sarv.Shell;

/// <summary>What the blackboard gets from the app: its words, and the folders for its files.</summary>
internal static class KeptBoards
{
    public static BoardWords Words { get; } = new()
    {
        Title = Texts.Get(Text.BoardTitle),
        Close = Texts.Get(Text.BoardClose),
        Screen = Texts.Get(Text.BoardScreen),
        Boards = Texts.Get(Text.Boards),
        KeepScreen = Texts.Get(Text.BoardKeepScreen),
        Pen = Texts.Get(Text.BoardPen),
        Undo = Texts.Get(Text.Undo),
        New = Texts.Get(Text.BoardNew),
        Export = Texts.Get(Text.BoardExport),
        ExportPicture = Texts.Get(Text.BoardExportPicture),
        ExportPictureHelp = Texts.Get(Text.BoardExportPictureHelp),
        ExportPdf = Texts.Get(Text.BoardExportPdf),
        ExportPdfHelp = Texts.Get(Text.BoardExportPdfHelp),
        Exported = Texts.Get(Text.BoardExported),
        NotExported = Texts.Get(Text.BoardNotExported),
        NotExportedDiskFull = Texts.Get(Text.BoardExportDiskFull),
        WriteHere = Texts.Get(Text.BoardWriteHere),
        Drawing = Texts.Get(Text.BoardDrawing),
        MoreBoards = Texts.Get(Text.BoardMore),
        NoBoards = Texts.Get(Text.BoardNone),
        CannotOpen = Texts.Get(Text.BoardCannotOpen),
        NotKept = Texts.Get(Text.BoardNotKept),
        NotKeptDiskFull = Texts.Get(Text.BoardDiskFull),
        Untitled = made => Texts.Get(Text.BoardUntitled, Days.WithYear(made.LocalDateTime)),
        Day = day => Days.Name(day.LocalDateTime, DateTime.Now),
    };

    public static BoardKeeper In(SarvFolders folders, ISettingsStore settings) => new(folders.Boards, TimeProvider.System)
    {
        Words = Words, Drawings = folders.Saved, Draw = page => SavedPicture.Make(page, settings.Current.PenColour, ScaleOf(page)),
    };

    /// <summary>They go where the saved drawings are, because the student looks for both there.</summary>
    public static BoardExports ExportsTo(SarvFolders folders) => new(folders.Saved) { Words = Words };

    /// <summary>A saved page does not say how large its monitor showed things. Most come from one that is still there.</summary>
    private static double ScaleOf(SavedPage page) =>
        Monitors.All().FirstOrDefault(m => (m.Bounds.Width, m.Bounds.Height) == (page.Width, page.Height))?.Scale ?? 1;
}
