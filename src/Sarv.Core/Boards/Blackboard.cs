using System.Globalization;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Boards;

public enum Writer
{
    Teacher,
    Student,
}

/// <param name="Width">In units of the board. Where the pen was pressed harder or less, it is wider or narrower.</param>
public sealed record PenStroke(IReadOnlyList<Pt> Points, string Colour, double Width)
{
    /// <summary>How hard the pen was pressed at each point, from 0 to 1. Null when whatever drew it cannot tell.</summary>
    public IReadOnlyList<double>? Pressures { get; init; }
}

/// <param name="Credit">Who made it and under which licence, as shown below it.</param>
/// <param name="Source">The address of the page it is from.</param>
public sealed record PictureData(byte[] Png, int Width, int Height, string Credit, string? Source);

/// <param name="Answer">The answer it came with.</param>
/// <param name="Content">A command for which <see cref="Blackboard.IsBlock"/> is true.</param>
public sealed record BoardBlock(string Id, Guid Answer, Writer By, ScriptCommand Content)
{
    /// <summary>Its top left corner, once the student has moved it. The others flow.</summary>
    public Pt? PinnedAt { get; init; }

    /// <summary>What was found for a <see cref="Script.Picture"/>, once it has arrived.</summary>
    public PictureData? Picture { get; init; }

    /// <summary>Drawn on this block. Points count from its top left corner, so that they move with it.</summary>
    public IReadOnlyList<PenStroke> Strokes { get; init; } = [];
}

public sealed record TalkLine(bool IsStudent, string Text);

/// <summary>All of a board at one moment.</summary>
/// <param name="Page">The size of one page. A board grows downwards, page by page.</param>
/// <param name="Blocks">In the order in which they flow.</param>
/// <param name="Strokes">Drawn beside the blocks, in places on the board.</param>
/// <param name="Talk">What was said while it was open.</param>
public sealed record BoardState(
    Guid Id, string Title, DateTimeOffset Made, SizeD Page,
    IReadOnlyList<BoardBlock> Blocks, IReadOnlyList<PenStroke> Strokes, IReadOnlyList<TalkLine> Talk)
{
    /// <summary>The student gave the title. Else it follows what is on the board.</summary>
    public bool IsTitleGiven { get; init; }
}

/// <summary>
/// What is on a board, and the way back. Use it from one thread. The state is replaced rather than changed, so one taken
/// earlier stays as it was.
/// </summary>
public sealed class Blackboard(BoardState state)
{
    private const int LongestTitle = 60;

    /// <summary>The title that the student gave. Null while it follows what is on the board.</summary>
    private string? _given = state.IsTitleGiven ? state.Title : null;

    // The states before each step of the student or the AI, newest last.
    private readonly List<BoardState> _before = [];
    private int _lastId = state.Blocks.Select(b => Number(b.Id)).DefaultIfEmpty().Max();

    public event Action? Changed;

    /// <summary>At first as it was given, also its title. Only a change makes it another one.</summary>
    public BoardState State { get; private set; } = state.Title.Length > 0 ? state : Titled(state, null);

    /// <summary>Whether this command is something to put on a board.</summary>
    public static bool IsBlock(ScriptCommand content) =>
        content is BoardText or Definition or Formula or Table or Steps or Sketch or Picture;

    /// <summary>Its name is never used again, so that the AI cannot change another block than it means.</summary>
    /// <param name="pinnedAt">See <see cref="BoardBlock.PinnedAt"/>.</param>
    /// <exception cref="ArgumentException">The content is nothing for a board, or a part that it needs is empty.</exception>
    public BoardBlock Add(Guid answer, Writer by, ScriptCommand content, Pt? pinnedAt = null)
    {
        var block = new BoardBlock($"b{++_lastId}", answer, by, Checked(content)) { PinnedAt = pinnedAt };
        Step(State with { Blocks = [.. State.Blocks, block] });
        return block;
    }

    /// <summary>
    /// Writes a block anew at its place, with its strokes. Its picture stays only if the same one is still wanted.
    /// False when there is no such block, as with the others below.
    /// </summary>
    /// <param name="by">Who wrote it anew, when it is theirs from now on.</param>
    /// <exception cref="ArgumentException">The content is nothing for a board, or a part that it needs is empty.</exception>
    public bool Replace(string id, ScriptCommand content, Writer? by = null)
    {
        Checked(content);
        return Step(id, b => b with
        {
            By = by ?? b.By, Content = content, Picture = SearchOf(b.Content) == SearchOf(content) ? b.Picture : null,
        });
    }

    /// <summary>
    /// Gives a block the picture it asked for. This is not a step for <see cref="Undo"/>: the states before get the
    /// picture too, because nobody would bring it a second time. False when the block is gone by now or wants another.
    /// </summary>
    /// <param name="wanted">What was searched for. By now the block may want another picture, which this must not become.</param>
    public bool SetPicture(string id, Picture wanted, PictureData picture) => EndSearch(id, wanted, b => b with { Picture = picture });

    /// <summary>
    /// The picture that a block asked for cannot be had, so its caption becomes a note. As with <see cref="SetPicture"/>,
    /// this is not a step, or Undo would bring back an empty frame that nobody fills.
    /// </summary>
    public bool GiveUpPicture(string id, Picture wanted) =>
        EndSearch(id, wanted, b => b is { Picture: null, Content: Picture p } ? b with { Content = new BoardText(BoardTextKind.Note, p.Caption) } : b);

    /// <summary>Keeps a block at this place, with its top left corner there.</summary>
    public bool Pin(string id, Pt at) => Step(id, b => b with { PinnedAt = at });

    /// <summary>
    /// Removes a block as if it had never been there: no <see cref="Undo"/> brings it back. For one that no pen can write.
    /// False when it is neither on the board nor in a step.
    /// </summary>
    public bool Forget(string id) => Erase(b => b.Id == id, _ => null);

    /// <summary>
    /// Makes a block again what it was before it was written anew, as if that had never happened: no <see cref="Undo"/>
    /// brings the new content back. For one that no pen can write. False when that content is nowhere any more.
    /// </summary>
    /// <param name="written">The content that goes. Another one that came after it stays.</param>
    /// <param name="before">The block as it was. Its place and its strokes are still those of now.</param>
    public bool TakeBack(string id, ScriptCommand written, BoardBlock before) => Erase(
        b => b.Id == id && ReferenceEquals(b.Content, written),
        b => b with { By = before.By, Content = before.Content, Picture = before.Picture });

    public bool Remove(string id)
    {
        if (State.Blocks.All(b => b.Id != id))
        {
            return false;
        }

        Step(State with { Blocks = [.. State.Blocks.Where(b => b.Id != id)] });
        return true;
    }

    /// <param name="block">The block it is drawn on, or null for the empty board. See <see cref="BoardBlock.Strokes"/>.</param>
    public void AddStroke(PenStroke stroke, string? block)
    {
        if (block is null)
        {
            Step(State with { Strokes = [.. State.Strokes, stroke] });
        }
        else
        {
            Step(block, b => b with { Strokes = [.. b.Strokes, stroke] });
        }
    }

    /// <summary>
    /// Gives the board a title of its own. Until then it has that of the first heading, or the first question. This is no
    /// step for <see cref="Undo"/>.
    /// </summary>
    /// <returns>False when this is no title, or the same.</returns>
    public bool Rename(string title)
    {
        var given = Shortened(title);
        if (given.Length == 0 || given == _given)
        {
            return false;
        }

        _given = given;
        Show(State);
        return true;
    }

    /// <summary>Talk is not a step for <see cref="Undo"/>: it was said, whatever becomes of the board.</summary>
    public void AddTalk(TalkLine line) => Show(State with { Talk = [.. State.Talk, line] });

    public bool CanUndo => _before.Count > 0;

    /// <summary>Takes back the last step. False when there is none.</summary>
    public bool Undo()
    {
        if (_before.Count == 0)
        {
            return false;
        }

        var last = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        Show(last with { Talk = State.Talk });
        return true;
    }

    /// <summary>The 3 of "b3", or 0 for any other text.</summary>
    internal static int Number(string id) =>
        id.StartsWith('b') && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && id == $"b{n}" ? n : 0;

    private static BoardState Titled(BoardState board, string? given)
    {
        var title = given ?? Shortened(
            board.Blocks.Select(b => b.Content).OfType<BoardText>().FirstOrDefault(t => t.Kind == BoardTextKind.Heading)?.Text
            ?? board.Talk.FirstOrDefault(t => t.IsStudent)?.Text ?? "");
        return (title, given is not null) == (board.Title, board.IsTitleGiven) ? board : board with { Title = title, IsTitleGiven = given is not null };
    }

    /// <summary>In one line, and with whole words if it has any. Hindi letters of several signs stay whole.</summary>
    private static string Shortened(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var letters = new StringInfo(line);
        if (letters.LengthInTextElements <= LongestTitle)
        {
            return line;
        }

        var start = letters.SubstringByTextElements(0, LongestTitle);
        var end = start.LastIndexOf(' ');
        return (end > 0 ? start[..end] : start) + "…";
    }

    private static string? SearchOf(ScriptCommand content) => (content as Picture)?.Search;

    /// <summary>A block that its file could not give back would be lost without a word. So the parser itself is asked.</summary>
    private static ScriptCommand Checked(ScriptCommand content)
    {
        if (!IsBlock(content))
        {
            throw new ArgumentException($"{content.GetType().Name} is not something for a board.", nameof(content));
        }

        var parser = new ScriptParser();
        parser.Feed(ScriptWriter.Line(content) + "\n");
        return parser.Skipped is [var skipped, ..]
            ? throw new ArgumentException($"This block could not be read again: {skipped.Reason}.", nameof(content))
            : content;
    }

    /// <summary>Changes a block now and in the states before, if it still wants the picture that was searched for.</summary>
    private bool EndSearch(string id, Picture wanted, Func<BoardBlock, BoardBlock> change)
    {
        for (var i = 0; i < _before.Count; i++)
        {
            _before[i] = WithChange(_before[i]);
        }

        if (!State.Blocks.Any(IsMeant))
        {
            return false;
        }

        Show(WithChange(State));
        return true;

        bool IsMeant(BoardBlock b) => b.Id == id && SearchOf(b.Content) == wanted.Search;

        BoardState WithChange(BoardState s) => s with { Blocks = [.. s.Blocks.Select(b => IsMeant(b) ? change(b) : b)] };
    }

    /// <summary>Changes the blocks that are meant now and in the states before, or takes them away. False when there are none.</summary>
    private bool Erase(Func<BoardBlock, bool> isMeant, Func<BoardBlock, BoardBlock?> change)
    {
        var all = _before.Append(State).ToList();
        if (!all.Any(s => s.Blocks.Any(isMeant)))
        {
            return false;
        }

        // A step in which nothing else happened is none any more. Else Undo would seem to do nothing once.
        var kept = new List<BoardState>();
        foreach (var state in all.Select(s => s with { Blocks = [.. s.Blocks.Select(b => isMeant(b) ? change(b) : b).OfType<BoardBlock>()] }))
        {
            if (kept.Count == 0 || !kept[^1].Blocks.SequenceEqual(state.Blocks) || !ReferenceEquals(kept[^1].Strokes, state.Strokes))
            {
                kept.Add(state);
            }
        }

        _before.Clear();
        _before.AddRange(kept.Take(kept.Count - 1));
        Show(kept[^1] with { Talk = State.Talk });
        return true;
    }

    private bool Step(string id, Func<BoardBlock, BoardBlock> change)
    {
        if (State.Blocks.All(b => b.Id != id))
        {
            return false;
        }

        Step(State with { Blocks = [.. State.Blocks.Select(b => b.Id == id ? change(b) : b)] });
        return true;
    }

    private void Step(BoardState next)
    {
        _before.Add(State);
        Show(next);
    }

    private void Show(BoardState next)
    {
        State = Titled(next, _given);
        Changed?.Invoke();
    }
}
