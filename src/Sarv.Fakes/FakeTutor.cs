using System.Runtime.CompilerServices;
using Sarv.Core.Script;
using Sarv.Core.Teaching;

namespace Sarv.Fakes;

/// <summary>Answers with what the test prepared.</summary>
public sealed class FakeTutor(TimeProvider time, CallLog? log = null) : ITutor
{
    private int _running;

    /// <summary>What the next answers are made of. When none is left, the last one is used again.</summary>
    public Queue<FakeAnswer> Answers { get; } = [];

    public List<TutorQuestion> Questions { get; } = [];

    /// <summary>True when two questions were ever asked at once, which real tutors do not allow.</summary>
    public bool WasAskedTwiceAtOnce { get; private set; }

    /// <summary>How long it takes to stop an answer after it was cancelled.</summary>
    public TimeSpan StopDelay { get; set; }

    private FakeAnswer _last = new([new Say("Hello.")]);

    public Task PrepareAsync(bool forBoard, CancellationToken ct)
    {
        log?.Add(forBoard ? "tutor prepare for the board" : "tutor prepare");
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, [EnumeratorCancellation] CancellationToken ct)
    {
        log?.Add($"ask {question.Text}");
        WasAskedTwiceAtOnce |= Interlocked.Increment(ref _running) > 1;
        lock (Questions)
        {
            Questions.Add(question);
            _last = Answers.TryDequeue(out var next) ? next : _last;
        }

        try
        {
            var answer = _last;
            await Wait(answer.BeforeFirst, ct);
            foreach (var command in answer.Commands)
            {
                ct.ThrowIfCancellationRequested();
                yield return command;
                await Wait(answer.Between, ct);
            }

            await Wait(answer.BeforeEnd, ct);
            if (answer.Failure is { } failure)
            {
                throw failure;
            }
        }
        finally
        {
            if (ct.IsCancellationRequested)
            {
                await Wait(StopDelay, default);
            }

            Interlocked.Decrement(ref _running);
        }
    }

    public ValueTask DisposeAsync() => default;

    private Task Wait(TimeSpan delay, CancellationToken ct) =>
        delay == TimeSpan.Zero ? Task.CompletedTask : Task.Delay(delay, time, ct);
}

/// <param name="Failure">How the answer ends; null when it ends well.</param>
public sealed record FakeAnswer(IReadOnlyList<ScriptCommand> Commands, Exception? Failure = null)
{
    public TimeSpan BeforeFirst { get; init; }

    public TimeSpan Between { get; init; }

    public TimeSpan BeforeEnd { get; init; }
}
