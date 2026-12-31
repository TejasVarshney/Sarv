using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Sarv.AI.ClaudeCode;

namespace Sarv.AI.Tests;

/// <summary>Replays recorded output. Each line written to it lets the next part of the recording out.</summary>
internal sealed class FakeProcess(params string[][] parts) : IJsonLineProcess
{
    private readonly Channel<string> _output = Channel.CreateUnbounded<string>();
    private int _next;

    public List<string> Written { get; } = [];

    /// <summary>Whether the process ends once all parts are out, instead of waiting for more questions.</summary>
    public bool ExitsAtEnd { get; init; }

    public bool Disposed { get; private set; }

    public static string[] Recording(string name) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "recordings", name + ".jsonl"));

    /// <summary>A recording split into one part per question.</summary>
    public static string[][] Turns(string name)
    {
        var turns = new List<string[]>();
        var turn = new List<string>();
        foreach (var line in Recording(name))
        {
            turn.Add(line);
            if (line.StartsWith("{\"type\": \"result\"", StringComparison.Ordinal))
            {
                turns.Add([.. turn]);
                turn.Clear();
            }
        }

        return [.. turns];
    }

    public Task WriteAsync(string line, CancellationToken ct)
    {
        Written.Add(line);
        if (_next < parts.Length)
        {
            foreach (var output in parts[_next++])
            {
                _output.Writer.TryWrite(output);
            }
        }

        if (_next == parts.Length && ExitsAtEnd)
        {
            _output.Writer.TryComplete();
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<string> ReadAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var line in _output.Reader.ReadAllAsync(ct))
        {
            yield return line;
        }
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        _output.Writer.TryComplete();
        return default;
    }
}
