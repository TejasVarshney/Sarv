namespace Sarv.AI;

/// <summary>
/// A conversation that may quietly start its program again while it hands over a question. Whoever asks can tell
/// afterwards by the count, and give the new one a summary.
/// </summary>
internal interface ICountsStarts
{
    /// <summary>How many programs were started so far.</summary>
    int Starts { get; }
}
