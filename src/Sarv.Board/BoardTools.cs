using System.Diagnostics;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;
using Windows.System;

namespace Sarv.Board;

public enum BoardTool
{
    Select,
    Pen,
}

/// <summary>What the student points with.</summary>
public enum PointerKind
{
    Mouse,
    Pen,
    Finger,
}

/// <summary>What the student is doing on the board at a moment, for the drawing thread.</summary>
/// <param name="Chosen">The block with the frame.</param>
/// <param name="Moving">A block on its way with the hand, and where it is now. Only at the end it becomes a step.</param>
/// <param name="Points">How many points of the trail there are to draw.</param>
internal sealed record BoardHand(string? Chosen, (string Id, Pt At)? Moving, OpenText? Text, PenTrail? Trail, int Points)
{
    /// <summary>The layout must not move this one now.</summary>
    public string? Held => Text?.Block ?? Moving?.Id ?? Trail?.Home;
}

/// <summary>
/// The student's own hand: turns pointer and keys into changes of the board. Everything comes as plain values, in places of
/// the window. Use it on the thread that changes the board. Each board gets its own.
/// </summary>
public sealed class BoardTools
{
    /// <summary>A hand trembles a little in a click.</summary>
    private const double Slack = 4;

    private const double PenWidth = 3;

    private const double Notch = 96, ZoomNotch = 1.15;

    /// <summary>Half the distance of the dots.</summary>
    private const double Nudge = 14, SmallNudge = 2;

    private static readonly TextPlace NotePlace = BlockMaker.TextOf(new BoardText(BoardTextKind.Note, ""))!.Value;

    private readonly Blackboard _board;
    private readonly BoardView _view;
    private readonly Fingers _fingers;
    private BoardTool _tool;

    /// <summary>Of the mouse or a pen. Fingers are apart, for the ball of the hand lies on the screen while a pen draws.</summary>
    private Press? _press;
    private PenTrail? _trail;

    private (string Id, Pt At)? _moving;

    /// <summary>It is moved with the keys.</summary>
    private bool _isNudged;

    /// <summary>A text that Esc threw away, until the student does something else with the board.</summary>
    private OpenText? _thrownAway;

    public BoardTools(Blackboard board, BoardView view)
    {
        (_board, _view, _fingers) = (board, view, new(view));
        board.Changed += FollowBoard;
    }

    /// <summary>Something else is to be seen: the frame, the text box, the trail of the pen or what is chosen in the toolbar.</summary>
    public event Action? Changed;

    public BoardTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == value)
            {
                return;
            }

            Finish();
            (_tool, _thrownAway) = (value, null);
            Choose(value == BoardTool.Pen ? null : Chosen);
        }
    }

    public string? Chosen { get; private set; }

    /// <summary>The text box that is open. Its place is on the board, so it goes along when the student scrolls.</summary>
    public OpenText? Text { get; private set; }

    public bool CanUndo => _board.CanUndo || _thrownAway is not null;

    public BoardView View => _view;

    /// <summary>What of the chosen block can be read out.</summary>
    internal ScriptCommand? ChosenContent => BlockOf(Chosen)?.Content;

    internal BoardHand Hand => new(Chosen, _moving, Text, _trail, _trail?.Count ?? 0);

    /// <param name="id">Tells fingers from each other.</param>
    /// <param name="pressure">From 0 to 1. Null when it cannot be told.</param>
    public void Down(Pt at, PointerKind kind = PointerKind.Mouse, uint id = 0, double? pressure = null)
    {
        if (_press is not null)
        {
            // One hand at a time.
            return;
        }

        KeepText();
        EndNudge();
        if (kind == PointerKind.Finger)
        {
            _fingers.Down(at, id);
            return;
        }

        _fingers.End();
        var place = _view.ToBoard(at);
        var block = _view.BlockAt(place);
        if (Tool == BoardTool.Pen)
        {
            _trail = new(block, block is null ? default : CornerOf(block), Chalk.Dark.Student, PenWidth);
            (_press, Chosen, _thrownAway) = (new(at, id, null, default), null, null);
            _trail.Draw(place, _view.Camera.Zoom, pressure, isLast: false);
            Tell();
            return;
        }

        var corner = block is null ? default : CornerOf(block);
        _press = new(at, id, block, new(place.X - corner.X, place.Y - corner.Y));
        Choose(block);
    }

    public void Move(Pt at, PointerKind kind = PointerKind.Mouse, uint id = 0, double? pressure = null)
    {
        if (kind == PointerKind.Finger)
        {
            _fingers.Move(at, id);
            return;
        }

        if (_press is not { } press || press.Id != id)
        {
            return;
        }

        if (_trail is not null)
        {
            _trail.Draw(_view.ToBoard(at), _view.Camera.Zoom, pressure, isLast: false);
            press.Last = at;
            Tell();
            return;
        }

        if (!press.IsDragging && at.DistanceTo(press.At) <= Slack)
        {
            return;
        }

        press.IsDragging = true;
        var before = press.Last;
        press.Last = at;
        if (press.Block is null)
        {
            _view.Pan(at.X - before.X, at.Y - before.Y);
        }
        else
        {
            MoveBlock(press);
        }
    }

    public void Up(Pt at, uint id = 0)
    {
        if (_press is not { } press || press.Id != id)
        {
            if (_fingers.Up(id) && Tool == BoardTool.Select)
            {
                Choose(_view.BlockAt(_view.ToBoard(at)));
            }

            return;
        }

        if (_trail is not null)
        {
            _trail.Draw(_view.ToBoard(at), _view.Camera.Zoom, null, isLast: true);
        }
        else if (press.IsDragging)
        {
            Move(at, id: id);
        }

        _press = null;
        EndStroke();
        EndMove();
    }

    /// <summary>Windows took the pointer away. What it did until then counts, but where it is now means nothing.</summary>
    public void Lose(uint id)
    {
        if (_press is { } press && press.Id == id)
        {
            Up(press.Last, id);
        }
        else
        {
            _fingers.Up(id);
        }
    }

    public void DoubleClick(Pt at, PointerKind kind = PointerKind.Mouse)
    {
        if (Tool == BoardTool.Pen || (kind == PointerKind.Finger && _press is not null))
        {
            return;
        }

        (_press, _moving) = (null, null);
        KeepText();
        var place = _view.ToBoard(at);
        if (_view.BlockAt(place) is { } block)
        {
            Open(block);
        }
        else
        {
            // The pointer is in the middle of the first line.
            OpenNote(new(place.X, place.Y - (NotePlace.Size * 0.75)));
        }
    }

    /// <param name="notches">Of the wheel. Away from the student is more than 0.</param>
    public void Wheel(Pt at, double notches, bool zooms = false, bool sideways = false)
    {
        EndNudge();
        if (zooms)
        {
            _view.Zoom(Math.Pow(ZoomNotch, notches), at);
        }
        else
        {
            _view.Pan(sideways ? notches * Notch : 0, sideways ? 0 : notches * Notch);
        }

        if (_press is { IsDragging: true, Block: not null } press)
        {
            press.Last = at;
            MoveBlock(press);
        }
    }

    /// <returns>Whether it meant something here. In a text box, every key is for the text.</returns>
    public bool Key(VirtualKey key, VirtualKeyModifiers with = VirtualKeyModifiers.None)
    {
        if (Text is not null || (with & (VirtualKeyModifiers.Menu | VirtualKeyModifiers.Windows)) != 0)
        {
            return false;
        }

        var isShift = with.HasFlag(VirtualKeyModifiers.Shift);
        if (with.HasFlag(VirtualKeyModifiers.Control))
        {
            return WithControl(key);
        }

        switch (key)
        {
            case VirtualKey.Left:
                return Arrow(-1, 0, isShift);
            case VirtualKey.Right:
                return Arrow(1, 0, isShift);
            case VirtualKey.Up:
                return Arrow(0, -1, isShift);
            case VirtualKey.Down:
                return Arrow(0, 1, isShift);
        }

        EndNudge();
        switch (key)
        {
            case VirtualKey.P when _press is null:
                Tool = Tool == BoardTool.Pen ? BoardTool.Select : BoardTool.Pen;
                return true;
            case VirtualKey.Delete when Chosen is { } chosen:
                (_press, _moving, _thrownAway) = (null, null, null);
                _board.Remove(chosen);
                return true;
            case VirtualKey.Enter when _press is null:
                OpenChosen();
                return true;
            case VirtualKey.Tab:
                return ChooseNext(isShift ? -1 : 1);
            case VirtualKey.PageUp:
                _view.Pan(0, _view.Window.Height * 0.85);
                return true;
            case VirtualKey.PageDown:
                _view.Pan(0, -_view.Window.Height * 0.85);
                return true;
            default:
                return false;
        }
    }

    public void KeyUp(VirtualKey key)
    {
        if (key is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down)
        {
            EndNudge();
        }
    }

    /// <summary>The keys go to another window from now on, and so does the release of one that is down.</summary>
    public void LetGoOfKeys() => EndNudge();

    /// <summary>Closes the text box and writes what stands in it on the board. Without a word in it, all stays as it was.</summary>
    public void KeepText()
    {
        if (Text is not { } text)
        {
            return;
        }

        // First, so that no one sees the box and the new writing together.
        Text = null;
        try
        {
            if (text.Result is { } content)
            {
                if (text.Block is not { } block || !_board.Replace(block, content, Writer.Student))
                {
                    // A note of their own, or a block that the AI took away meanwhile.
                    block = _board.Add(default, Writer.Student, content, text.Corner.Rounded()).Id;
                }

                Chosen = block;
            }
        }
        catch (ArgumentException e)
        {
            Trace.TraceWarning($"A text cannot be on the blackboard: {e.Message}");
        }

        Tell();
    }

    /// <summary>Closes the text box and leaves everything as it was. Right after that, an undo brings the words back.</summary>
    public void LeaveText()
    {
        if (Text is { } text)
        {
            (Text, _thrownAway) = (null, text.Result is null ? null : text);
            Tell();
        }
    }

    /// <summary>Opens the text box again that was left last, with its words. False when there is none, or something else came after it.</summary>
    public bool BringTextBack()
    {
        if (_thrownAway is not { } text || Text is not null || _trail is not null || _moving is not null)
        {
            return false;
        }

        _press = null;
        Show(text.Again(text.Block is { } block && BlockOf(block) is not null ? CornerOf(block) : text.Corner));
        return true;
    }

    /// <summary>
    /// Takes back what is under way, or else the last step on the board, whoever did it. New words in an open text box are
    /// only kept by it: there is no way forward again, so they would be gone.
    /// </summary>
    public void Undo()
    {
        var hasNewWords = Text?.Result is not null;
        KeepText();
        EndNudge();
        if (hasNewWords || BringTextBack())
        {
            return;
        }

        if (_trail is not null || _moving is not null)
        {
            (_trail, _moving, _press) = (null, null, null);
        }
        else
        {
            _board.Undo();
        }

        Tell();
    }

    /// <summary>Somebody else needs the board now. What is under way is done as far as it came, and nothing is lost.</summary>
    public void Finish()
    {
        KeepText();
        _press = null;
        _fingers.End();
        EndStroke();
        EndMove();
    }

    /// <summary>Another board takes the place of this one. What is under way is done, and nothing is heard of it any more.</summary>
    public void Detach()
    {
        Finish();
        _board.Changed -= FollowBoard;
    }

    /// <summary>
    /// Moves the board so far that a text box is in sight, which grows as the student writes. When the window has no room for
    /// all of it, at least the cursor is.
    /// </summary>
    /// <param name="box">In the window, as the cursor.</param>
    public void Uncover(RectD box, RectD caret)
    {
        const double spare = 12;
        var window = _view.Window;

        // The toolbar is at the lower edge.
        var x = Shift(box.X, box.Right, caret.X, caret.Right, window.Width - spare);
        var y = Shift(box.Y, box.Bottom, caret.Y, caret.Bottom, window.Height - BoardLayout.Margin);
        if (x != 0 || y != 0)
        {
            _view.Pan(x, y);
        }

        static double Shift(double from, double to, double caretFrom, double caretTo, double end)
        {
            if (to - from > end - spare)
            {
                (from, to) = (caretFrom, caretTo);
            }

            return from < spare ? spare - from : Math.Min(0, end - to);
        }
    }

    private BoardBlock? BlockOf(string? id) => _board.State.Blocks.FirstOrDefault(b => b.Id == id);

    /// <summary>One that was just put somewhere may not be drawn there yet, so its own word counts first.</summary>
    private Pt CornerOf(string block) =>
        BlockOf(block)?.PinnedAt ?? (_view.Blocks.FirstOrDefault(b => b.Id == block).Area is var area ? new(area.X, area.Y) : default);

    private void Tell()
    {
        _view.IsHeld = Text is not null || _moving is not null || _trail is not null;
        Changed?.Invoke();
    }

    private void Choose(string? block)
    {
        Chosen = block;
        Tell();
    }

    /// <summary>The AI or a step back may have taken what the student has in hand.</summary>
    private void FollowBoard()
    {
        if (Chosen is not null && BlockOf(Chosen) is null)
        {
            Chosen = null;
        }

        if (_moving is { } moving && BlockOf(moving.Id) is null)
        {
            (_moving, _press) = (null, null);
        }

        Tell();
    }

    private bool WithControl(VirtualKey key)
    {
        // The two beside the letters have no names.
        const VirtualKey plus = (VirtualKey)187, minus = (VirtualKey)189;
        var middle = new Pt(_view.Window.Width / 2, _view.Window.Height / 2);
        switch (key)
        {
            case VirtualKey.Z:
                Undo();
                return true;
            case VirtualKey.Add or plus:
                Wheel(middle, 1, zooms: true);
                return true;
            case VirtualKey.Subtract or minus:
                Wheel(middle, -1, zooms: true);
                return true;
            default:
                return false;
        }
    }

    private bool Arrow(int x, int y, bool isSmall)
    {
        if (_press is not null)
        {
            return true;
        }

        if (Chosen is not { } chosen)
        {
            _view.Pan(-x * Notch, -y * Notch);
            return true;
        }

        var by = isSmall ? SmallNudge : Nudge;
        var at = _moving?.At ?? CornerOf(chosen);
        (_moving, _isNudged) = ((chosen, new(at.X + (x * by), at.Y + (y * by))), true);
        Tell();
        return true;
    }

    private bool ChooseNext(int step)
    {
        var drawn = _view.Blocks.ToDictionary(b => b.Id, b => b.Area);
        var ids = _board.State.Blocks.Select(b => b.Id).Where(drawn.ContainsKey).ToList();
        var next = Chosen is null ? (step > 0 ? 0 : ids.Count - 1) : ids.IndexOf(Chosen) + step;
        if (next < 0 || next >= ids.Count)
        {
            // On to the buttons.
            Choose(null);
            return false;
        }

        Choose(ids[next]);
        _view.GoTo(drawn[ids[next]]);
        return true;
    }

    private void OpenChosen()
    {
        if (Chosen is { } chosen)
        {
            Open(chosen);
            return;
        }

        // In the middle of what is seen, or below what stands there.
        var window = _view.Window;
        var at = _view.ToBoard(new((window.Width / 2) - 120, (window.Height / 2) - 20));
        while (_view.Blocks.FirstOrDefault(b => b.Area.Intersect(new(at.X, at.Y, 240, 40)).Width > 0).Area is { Width: > 0 } inTheWay)
        {
            at = at with { Y = inTheWay.Bottom + BoardLayout.Between };
        }

        OpenNote(at);
    }

    private void Open(string block)
    {
        if (BlockOf(block) is { } known && BlockMaker.TextOf(known.Content) is { } place)
        {
            Show(new(block, CornerOf(block), known.Content, place));
        }
    }

    private void Show(OpenText text)
    {
        (Chosen, Text, _thrownAway) = (text.Block, text, null);
        Tell();
    }

    /// <param name="at">Where its letters begin.</param>
    private void OpenNote(Pt at) =>
        Show(new(null, new(at.X - NotePlace.Left, at.Y - NotePlace.Top), new BoardText(BoardTextKind.Note, ""), NotePlace));

    private void MoveBlock(Press press)
    {
        var place = _view.ToBoard(press.Last);
        (_moving, _isNudged) = ((press.Block!, new(place.X - press.Grip.X, place.Y - press.Grip.Y)), false);
        Tell();
    }

    private void EndNudge()
    {
        if (_isNudged)
        {
            EndMove();
        }
    }

    private void EndMove()
    {
        if (_moving is not { } moving)
        {
            return;
        }

        (_moving, _isNudged, _thrownAway) = (null, false, null);
        _board.Pin(moving.Id, moving.At.Rounded());
        Tell();
    }

    private void EndStroke()
    {
        if (_trail is not { } trail)
        {
            return;
        }

        _trail = null;
        var hasHome = BlockOf(trail.Home) is not null;
        _board.AddStroke(trail.End(hasHome), hasHome ? trail.Home : null);
        Tell();
    }

    /// <summary>A button of the mouse or a pen, while it is down.</summary>
    /// <param name="Grip">Where it holds the block, from its corner.</param>
    private sealed record Press(Pt At, uint Id, string? Block, Pt Grip)
    {
        public Pt Last { get; set; } = At;

        public bool IsDragging { get; set; }
    }
}
