using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Sarv.AI.Programs;

namespace Sarv.AI.Tests;

/// <summary>
/// Replays recordings of Codex. In them, each reply has the name of the request it answers in place of its number.
/// </summary>
internal sealed class FakeCodex(params string[][] turns) : IJsonLineProcess
{
    private readonly Channel<string> _output = Channel.CreateUnbounded<string>();
    private readonly Queue<string[]> _turns = new(turns);

    public List<JsonElement> Written { get; } = [];

    public string Thread { get; init; } = Recording("normal")[0];

    /// <summary>What comes after the question was interrupted.</summary>
    public string[] AfterInterrupt { get; init; } = [];

    /// <summary>Whether the process ends after the last turn.</summary>
    public bool ExitsAtEnd { get; init; }

    public bool Disposed { get; private set; }

    public string? Account { get; init; } = """{"account":{"type":"chatgpt","email":"someone@example.com","planType":"plus"},"requiresOpenaiAuth":true}""";

    public static string[] Recording(string name) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "recordings", $"codex-{name}.jsonl"));

    /// <summary>What followed each question of a recording, up to the end of its answer.</summary>
    public static string[][] Turns(string name)
    {
        var turns = new List<List<string>>();
        foreach (var line in Recording(name))
        {
            if (line.StartsWith("{\"id\":\"turn/start\"", StringComparison.Ordinal))
            {
                turns.Add([]);
            }

            turns.LastOrDefault()?.Add(line);
        }

        return [.. turns.Select(t => t.ToArray())];
    }

    public IEnumerable<JsonElement> Requests(string method) =>
        Written.Where(w => w.TryGetProperty("method", out var m) && m.GetString() == method);

    public void Say(string line) => _output.Writer.TryWrite(line);

    public Task WriteAsync(string line, CancellationToken ct)
    {
        Assert.DoesNotContain('\n', line);
        var request = JsonDocument.Parse(line).RootElement;
        Written.Add(request);
        if (!request.TryGetProperty("method", out var method) || !request.TryGetProperty("id", out var id))
        {
            return Task.CompletedTask;
        }

        string[] answers = method.GetString() switch
        {
            "initialize" => ["""{"id":"initialize","result":{"userAgent":"sarv/0.180.0 (Windows)"}}"""],
            "account/read" => Account is null ? [] : [$$"""{"id":"account/read","result":{{Account}}}"""],
            "thread/start" => [Thread],
            "turn/start" => _turns.TryDequeue(out var turn) ? turn : [],
            "turn/interrupt" => AfterInterrupt,
            _ => [],
        };
        foreach (var answer in answers)
        {
            Say(answer.Replace($"{{\"id\":\"{method.GetString()}\"", $"{{\"id\":{id.GetRawText()}", StringComparison.Ordinal));
        }

        if (method.GetString() == "turn/start" && _turns.Count == 0 && ExitsAtEnd)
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
