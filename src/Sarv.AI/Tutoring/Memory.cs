namespace Sarv.AI.Tutoring;

/// <summary>The last questions and what was said, for a conversation that does not know them. Pictures are not kept.</summary>
internal sealed class Memory
{
    private const int MostExchanges = 8;
    private const int MostCharacters = 200;

    private readonly List<Exchange> _exchanges = [];

    // The answer the student heard last, until we are told how much of it they heard.
    private Exchange? _newest;

    public bool IsEmpty => _exchanges.Count == 0;

    /// <param name="said">Null or empty when only drawings came.</param>
    /// <param name="isWhole">Whether the answer came to its end.</param>
    public void Add(string question, IReadOnlyList<string> said, bool isWhole)
    {
        _newest = new(question, said, isWhole);
        _exchanges.Add(_newest);
        if (_exchanges.Count > MostExchanges)
        {
            _exchanges.RemoveAt(0);
        }
    }

    /// <summary>Nothing came of the last question, so what was heard "last" is not about the newest answer here.</summary>
    public void AddNothing() => _newest = null;

    /// <summary>Takes in how much of the newest answer the student heard.</summary>
    /// <returns>The question, if its answer was interrupted.</returns>
    public string? Hear(IReadOnlyList<string> heard)
    {
        if (_newest is not { } newest)
        {
            return null;
        }

        _newest = null;
        var wasInterrupted = !newest.IsWhole || newest.Said.Except(heard).Any();
        if (wasInterrupted)
        {
            _exchanges[^1] = newest with { Said = [.. heard.Distinct()] };
        }

        return wasInterrupted ? newest.Question : null;
    }

    public string Summary() => string.Join('\n', _exchanges.Select(e =>
        $"Student: {Short(e.Question)}\nYou: {(e.Said.Count > 0 ? Short(string.Join(' ', e.Said)) : "(only drew)")}"));

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ");
        return line.Length <= MostCharacters ? line : line[..(MostCharacters - 1)] + "…";
    }

    private sealed record Exchange(string Question, IReadOnlyList<string> Said, bool IsWhole);
}
