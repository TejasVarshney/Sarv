namespace Sarv.Core.Ai;

public sealed record AiImage(byte[] Png, int Width, int Height);

/// <summary>One question, with the picture it is about.</summary>
public sealed record AiTurn(string Text, AiImage? Image);

/// <param name="Instructions">What the AI is told before the first question.</param>
public sealed record AiOptions(string Instructions, string Model);

public enum AiFailure
{
    NotInstalled,
    SignedOut,
    Offline,
    UsageLimit,
    Refused,

    /// <summary>The answer was cut short, for example because it grew too long.</summary>
    Stopped,
    Unknown,
}

public sealed class AiException(AiFailure failure, string detail) : Exception(detail)
{
    public AiFailure Failure => failure;
}

/// <param name="Problem">Why it is not ready; null when it is.</param>
/// <param name="Detail">For the log or settings page, such as a version number.</param>
public sealed record AiStatus(bool Ready, AiFailure? Problem, string Detail);

/// <summary>A way to reach an AI, such as an installed agent or an API with a key.</summary>
public interface IAiConnection
{
    string Id { get; }

    /// <summary>Checks that it can be used, without asking the AI anything.</summary>
    Task<AiStatus> CheckAsync(CancellationToken ct);

    /// <exception cref="AiException">It cannot be started.</exception>
    Task<IAiConversation> StartAsync(AiOptions options, CancellationToken ct);
}

/// <summary>A conversation that remembers its earlier questions. One question at a time.</summary>
public interface IAiConversation : IAsyncDisposable
{
    /// <summary>
    /// False when the next question will go to a new process or session, which does not know the earlier questions.
    /// Look before each question.
    /// </summary>
    bool Remembers { get; }

    /// <summary>
    /// Sends a question and gives the answer as text chunks, as they arrive. Chunks do not follow line ends.
    /// Cancelling, or leaving the loop early, stops the answer; the next question then works as normal.
    /// </summary>
    /// <exception cref="AiException">The answer failed. Text already given stays valid, and a later question may work.</exception>
    IAsyncEnumerable<string> SendAsync(AiTurn turn, CancellationToken ct);
}
