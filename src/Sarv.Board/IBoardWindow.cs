using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Ink;

namespace Sarv.Board;

/// <summary>The full-screen window of the board. Only the thread of the windows uses it, but its events come on any.</summary>
internal interface IBoardWindow : IDisposable
{
    /// <summary>Its monitor got another size or scaling or was unplugged, so <see cref="Monitor"/> may be another one.</summary>
    event Action? MonitorChanged;

    /// <summary>The student wants to leave the board.</summary>
    event Action? CloseAsked;

    /// <summary>The student pressed the button for the list of boards: it is to come, or to go again.</summary>
    event Action? ListAsked;

    /// <summary>The list is to have more boards.</summary>
    event Action? MoreAsked;

    /// <summary>This one of the list is to be opened.</summary>
    event Action<KeptBoard>? Chosen;

    event Action? KeepScreenAsked;

    /// <summary>The student wants an empty board.</summary>
    event Action? NewAsked;

    /// <summary>The student pressed the button for exporting: the choice of how is to come, or to go again.</summary>
    event Action? ExportAsked;

    event Action<ExportKind>? ExportChosen;

    nint Handle { get; }

    MonitorInfo Monitor { get; }

    /// <summary>See <see cref="IBoardStage.OwnsEscape"/>. Any thread may ask.</summary>
    bool OwnsEscape { get; }

    /// <summary>Whether a window of another program lies over any part of it. Any thread may ask.</summary>
    bool IsUnderOthers { get; }

    /// <summary>See <see cref="IBoardStage.IsComposing"/>. Any thread may ask.</summary>
    bool IsComposing { get; }

    IBoardSurface Surface { get; }

    /// <summary>Whether Windows is set to show movements.</summary>
    bool HasMotion { get; }

    Chalk Chalk { set; }

    /// <summary>Set it before the window is shown. When false, it never takes the front or the keyboard.</summary>
    bool AsksForFront { set; }

    /// <summary>Whether there is something to keep, and so a button for it.</summary>
    bool CanKeepScreen { set; }

    /// <summary>Whether there is something to export, and so a button for it.</summary>
    bool CanExport { set; }

    /// <summary>Whether the choice of how to export is over the board.</summary>
    bool AsksHowToExport { set; }

    /// <summary>What the list over the board has. Null takes it away.</summary>
    BoardList? List { set; }

    /// <summary>The student's hand on the board that is open: it gets the pointer and the keys, and says what text box to show.</summary>
    BoardTools Tools { set; }

    /// <summary>A hand is writing just now, so what stands beside the board steps back.</summary>
    bool TeacherWrites { set; }

    /// <summary>Does what is slow the first time. Nothing of it can be seen.</summary>
    Task GetReadyAsync(MonitorInfo monitor);

    /// <summary>
    /// Covers the monitor and asks for the front. The window is see-through until the surface has drawn with
    /// <see cref="BoardFrame.Opacity"/>. Ends when its contents are ready for that.
    /// </summary>
    Task ShowAsync(MonitorInfo monitor);

    /// <summary>Comes above all other windows again, with the keyboard.</summary>
    void ComeToFront();

    /// <summary>Takes it from the screen, and gives the front back to the window that had it.</summary>
    void Hide();
}

/// <param name="Boards">The newest first.</param>
/// <param name="Current">The file of the board that is open, if it has one.</param>
/// <param name="Problem">Why the one that was chosen last did not open.</param>
internal sealed record BoardList(IReadOnlyList<KeptBoard> Boards, bool HasMore, string? Current, string? Problem);

/// <summary>What is drawn in the window. Only one thread uses it, but not the one of the windows.</summary>
internal interface IBoardSurface : IDisposable
{
    /// <summary>The graphics card was reset. Call <see cref="Reset"/>, and draw again. Comes on any thread.</summary>
    event Action? Lost;

    /// <summary>Makes the ink of a block, and keeps it for the next frame. The same block always gives the same.</summary>
    /// <returns>Null when this block cannot be drawn.</returns>
    /// <remarks>Without a graphics card, it gives the exception of Windows.</remarks>
    Made? Make(BoardBlock block, BoardLook look);

    /// <summary>Waits for the screen to be ready for it, and shows this in place of everything before.</summary>
    void Render(BoardFrame frame);

    /// <summary>Lets go of everything on the graphics card. The next frame makes it anew.</summary>
    void Reset();

    /// <summary>The same, and the window shows nothing any more. Only for a window that is hidden.</summary>
    void LetGo();
}

/// <param name="Duration">How long the hand takes.</param>
internal sealed record Made(SizeD Size, TimeSpan Duration);

/// <summary>What the ink of a block depends on, apart from the block.</summary>
internal sealed record BoardLook(MonitorInfo Monitor, Chalk Chalk, SizeD Page)
{
    /// <summary>A block must have a place in a column.</summary>
    public SizeD Most => new(BoardLayout.Column, Math.Max(100, Page.Height - (2 * BoardLayout.Margin)));

    /// <summary>Whether two states of a block have the same ink. A place and the strokes on it change nothing of that.</summary>
    public static bool IsSameInk(BoardBlock one, BoardBlock other) =>
        one.Id == other.Id && one.By == other.By && ReferenceEquals(one.Content, other.Content) && ReferenceEquals(one.Picture, other.Picture);
}

/// <summary>Everything that is on the screen at a moment.</summary>
/// <param name="Opacity">Of the whole window.</param>
/// <param name="Settling">How large the content is while the board opens. Its middle stays in its place.</param>
/// <param name="IsMoving">The next frame will have another camera or size, so keeping a picture of this one is no use.</param>
/// <param name="Chosen">The block with a frame round it.</param>
/// <param name="Trail">What the student is drawing.</param>
internal sealed record BoardFrame(
    BoardLook Look, Camera Camera, double Opacity, double Settling, bool IsMoving,
    IReadOnlyList<ShownBlock> Blocks, IReadOnlyList<PenStroke> Strokes, string? Chosen, ShownTrail? Trail)
{
    public bool Shows(BoardFrame? other) =>
        other is not null && Look == other.Look && Camera == other.Camera && Opacity.Equals(other.Opacity) && Settling.Equals(other.Settling)
        && IsMoving == other.IsMoving && Chosen == other.Chosen && Trail == other.Trail && ReferenceEquals(Strokes, other.Strokes) && Blocks.SequenceEqual(other.Blocks);
}

/// <param name="Count">How many of its points there are to draw.</param>
/// <param name="At">What its points count from.</param>
internal readonly record struct ShownTrail(PenTrail Trail, int Count, Pt At);

/// <param name="Block">The same object for as long as nothing in it changes.</param>
/// <param name="At">Its top left corner on the board.</param>
/// <param name="Since">How long the hand has been writing it. Null when it is finished.</param>
/// <param name="IsMoving">It is on its way to another place.</param>
/// <param name="Found">How far a picture that was found has come in place of its empty frame, from 0 to 1.</param>
/// <param name="IsOpen">Its text stands in a text box now, so only the strokes on it are drawn.</param>
/// <param name="Wiped">How much of it is wiped off already, from 0 to 1, to be written anew. Null when nobody wipes it.</param>
internal readonly record struct ShownBlock(BoardBlock Block, Pt At, TimeSpan? Since, bool IsMoving, double Found, bool IsOpen, double? Wiped)
{
    /// <summary>It looks the same in the next frame, if nobody touches it.</summary>
    public bool IsSettled => Since is null && !IsMoving && Found >= 1 && Wiped is null;

    public bool Equals(ShownBlock other) =>
        ReferenceEquals(Block, other.Block) && At == other.At && Since == other.Since && IsMoving == other.IsMoving
        && Found.Equals(other.Found) && IsOpen == other.IsOpen && Wiped.Equals(other.Wiped);

    public override int GetHashCode() => HashCode.Combine(Block.Id, At, Since, IsMoving, Found, IsOpen, Wiped);
}
