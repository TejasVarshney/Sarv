namespace Sarv.AI.Tutoring;

/// <summary>
/// The last questions and what was said, on the screen and on the board, for a conversation that does not know them.
/// Pictures are not kept.
/// </summary>
internal sealed class Memory
{
    private const int MostExchanges = 8;
    private const int MostCharacters = 200;

    private readonly List<Exchange> _exchanges = [];

    // The answer the student heard last, until we are told how much of it they heard.
    private Exchange? _newest;

    /// <summary>The number of the last exchange. They count from 1, also over the ones that are no longer here.</summary>
    public int Newest { get; private set; }

    /// <summary>The last answer, when the student interrupted it, until another question is answered.</summary>
    public (string Question, IReadOnlyList<string> Heard)? Interrupted { get; private set; }

    /// <param name="goesOn">Whether it was the rest of the answer before it.</param>
    /// <param name="said">Empty when only drawings came.</param>
    /// <param name="isWhole">Whether the answer came to its end.</param>
    /// <param name="board">The board it was given on, or null for the screen.</param>
    public void Add(string question, bool goesOn, IReadOnlyList<string> said, bool isWhole, Guid? board)
    {
        Interrupted = null;
        _newest = new(++Newest, question, goesOn, said, isWhole, board);
        _exchanges.Add(_newest);
        if (_exchanges.Count > MostExchanges)
        {
            _exchanges.RemoveAt(0);
        }
    }

    /// <summary>
    /// Takes in how much of the newest answer the student heard. Call it with every question, also one that then
    /// fails: what is heard "last" at the question after that says nothing new here.
    /// </summary>
    /// <param name="heard">
    /// May be from before the newest answer, when that was the rest of another and nothing of it was heard. So only
    /// its own sentences count.
    /// </param>
    public void Hear(IReadOnlyList<string> heard)
    {
        if (_newest is not { } newest)
        {
            return;
        }

        _newest = null;
        if (!newest.IsWhole || newest.Said.Except(heard).Any())
        {
            _exchanges[^1] = newest with { Said = [.. newest.Said.Where(heard.Contains)] };
            Interrupted = (newest.Question, HeardOf(newest.Question)!);
        }
    }

    /// <summary>What the student heard of the answer to the last question, over all tries to go on with it.</summary>
    /// <returns>Null when that question is not the last one here.</returns>
    public IReadOnlyList<string>? HeardOf(string question)
    {
        var parts = new List<Exchange>();
        for (var i = _exchanges.Count - 1; i >= 0 && _exchanges[i].Question == question; i--)
        {
            parts.Insert(0, _exchanges[i]);
            if (!_exchanges[i].GoesOn)
            {
                break;
            }
        }

        return parts.Count == 0 ? null : [.. parts.SelectMany(p => p.Said)];
    }

    public void Clear()
    {
        _exchanges.Clear();
        (_newest, Interrupted) = (null, null);
    }

    /// <param name="after">Only what came after the exchange with this number. 0 for all.</param>
    /// <param name="without">The board whose exchanges are told in another way, or null.</param>
    public string Summary(int after, Guid? without) => string.Join('\n', _exchanges.Where(e => e.Number > after && (without is null || e.Board != without)).Select(e =>
        $"Student: {Short(e.Question)}\nYou: {(e.Said.Count > 0 ? Short(string.Join(' ', e.Said)) : "(no words were heard)")}"));

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ");
        return line.Length <= MostCharacters ? line : line[..(MostCharacters - 1)] + "…";
    }

    private sealed record Exchange(int Number, string Question, bool GoesOn, IReadOnlyList<string> Said, bool IsWhole, Guid? Board);
}
