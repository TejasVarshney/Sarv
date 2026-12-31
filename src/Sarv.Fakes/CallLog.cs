namespace Sarv.Fakes;

/// <summary>What was asked of the fakes, in order. Share one between fakes to compare their order.</summary>
public sealed class CallLog
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    public void Add(string call)
    {
        lock (_calls)
        {
            _calls.Add(call);
        }
    }

    /// <summary>Where the first call that starts like this is, or -1.</summary>
    public int IndexOf(string start) => Calls.ToList().FindIndex(c => c.StartsWith(start, StringComparison.Ordinal));

    public int Count(string start) => Calls.Count(c => c.StartsWith(start, StringComparison.Ordinal));
}
