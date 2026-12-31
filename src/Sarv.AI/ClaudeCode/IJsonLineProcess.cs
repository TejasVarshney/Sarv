namespace Sarv.AI.ClaudeCode;

/// <summary>A running program that takes and gives one JSON message per line.</summary>
internal interface IJsonLineProcess : IAsyncDisposable
{
    Task WriteAsync(string line, CancellationToken ct);

    /// <summary>Lines as they come, until the program ends. Throws <see cref="IOException"/> if it ended with an error.</summary>
    IAsyncEnumerable<string> ReadAsync(CancellationToken ct);
}
