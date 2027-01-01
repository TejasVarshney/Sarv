using System.Diagnostics;
using System.Runtime.CompilerServices;
using Sarv.AI.Api;
using Sarv.AI.ClaudeCode;
using Sarv.AI.Codex;
using Sarv.Core.Ai;
using Sarv.Core.Script;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;

namespace Sarv.AI.Tutoring;

/// <summary>
/// Asks the AIs the student chose: Quick about the screen, and Deep on the blackboard. It keeps one conversation with
/// each as long as it can, also when both are the same AI, and tells each what was said without it.
/// </summary>
/// <param name="connections">Closed by whoever made them.</param>
/// <param name="log">Is told about lines of an answer that could not be read. The normal one is Windows' trace.</param>
public sealed class Tutor(IReadOnlyList<IAiConnection> connections, ISettingsStore settings, Action<string>? log = null)
    : ITutor, IAiChecks
{
    /// <summary>Every picture is read again with each later question, which costs time and the student's plan.</summary>
    private const int MostPictures = 12;

    private const int RightForGood = 3;

    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ClosingLimit = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private readonly Memory _memory = new();

    // By whether it is the one for the board.
    private readonly Dictionary<bool, Talk> _talks = [];
    private (int Width, int Height) _size = (1568, 980);
    private CancellationTokenSource _gettingReady = new();
    private volatile bool _mustForget;

    public IReadOnlyList<AiOffer> Offers { get; } = [.. connections.Select(c => c.Id switch
    {
        ConnectionIds.ClaudeCode => ClaudeCodeConnection.Offer,
        ConnectionIds.Codex => CodexConnection.Offer,
        ConnectionIds.Api => ApiConnection.Offer,
        _ => new(c.Id, c.Id, "", []),
    })];

    /// <remarks>During an answer it waits for its end, so that the conversation in use is never closed.</remarks>
    /// <exception cref="AiException">The AI cannot be used.</exception>
    public async Task PrepareAsync(bool forBoard, CancellationToken ct)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, _closing.Token, Volatile.Read(ref _gettingReady).Token);
        await _oneAtATime.WaitAsync(either.Token);
        try
        {
            await ForgetIfAskedAsync();
            await ReadyAsync(forBoard, either.Token);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    public async IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, [EnumeratorCancellation] CancellationToken ct)
    {
        // Before anything that can fail or be cancelled.
        _memory.Hear(question.HeardLast);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, _closing.Token);
        await _oneAtATime.WaitAsync(either.Token);
        try
        {
            await ForgetIfAskedAsync();
            var image = question.Picture.Image;
            _size = (image.Width, image.Height);
            var board = question.Board;
            var talk = await ReadyAsync(board is not null, either.Token);
            if (_memory.Interrupted is not null && _talks.TryGetValue(board is null, out var other))
            {
                // Only this one is told now how much was heard. The other may be the one that gave that answer.
                other.KnowsUpTo = Math.Min(other.KnowsUpTo, _memory.Newest - 1);
            }

            var knewUpTo = talk.KnowsUpTo;

            // A board keeps all that was said on it, also last week. The memory has only the newest of that.
            var newBoard = board is not null && !talk.Boards.Contains(board.Id) ? board : null;
            var isAnotherBoard = board is not null && talk.LastBoard is { } last && last != board.Id;
            var text = Wording.Of(
                question, talk.Size == _size ? null : _size, _memory.Summary(knewUpTo, newBoard?.Id), newBoard?.Talk ?? [], isAnotherBoard, _memory);
            talk.LastBoard = board?.Id;

            var parser = new ScriptParser();
            var said = new List<string>();
            var (hasCommands, isHandedOver, isWhole) = (false, false, false);
            var starts = talk.Starts;
            talk.Pictures++;
            try
            {
                await foreach (var piece in talk.Conversation.SendAsync(new(text, image), either.Token))
                {
                    foreach (var command in Take(parser.Feed(piece)))
                    {
                        yield return command;
                    }
                }

                foreach (var command in Take(parser.Complete()))
                {
                    yield return command;
                }

                isWhole = true;
            }
            finally
            {
                // Not every AI keeps a question whose answer was cut off. And a program that ended unnoticed was
                // started again for this question, and knows nothing before it.
                var isSame = talk.Starts == starts;
                var knowsAll = isWhole && (isSame || (knewUpTo == 0 && (board is null || newBoard is not null)));
                if (hasCommands && !isHandedOver)
                {
                    _memory.Add(question.Text, question.GoesOn, said, isWhole, board?.Id);
                }

                talk.KnowsUpTo = knowsAll ? _memory.Newest : 0;
                if (!isWhole || !isSame)
                {
                    talk.Boards.Clear();
                }

                if (knowsAll && board is not null)
                {
                    talk.Boards.Add(board.Id);
                }

                foreach (var line in parser.Skipped)
                {
                    Log($"A line of an answer was skipped: {line.Reason}: {line.Text}");
                }
            }

            IEnumerable<ScriptCommand> Take(IReadOnlyList<ScriptCommand> commands)
            {
                foreach (var command in commands)
                {
                    hasCommands = true;
                    isHandedOver |= command is OpenBoard;
                    if (command is Say say)
                    {
                        said.Add(say.Text);
                    }

                    yield return command;
                }
            }
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    public async Task<AiStatus> CheckAsync(string connectionId, CancellationToken ct) =>
        connections.FirstOrDefault(c => c.Id == connectionId) is { } connection
            ? await connection.CheckAsync(ct)
            : new(false, AiFailure.NotInstalled, $"There is no AI called '{connectionId}'.");

    public async Task<IReadOnlyList<string>> ApiModelsAsync(CancellationToken ct) =>
        connections.OfType<ApiConnection>().FirstOrDefault() is { } api ? await api.ModelsAsync(ct) : [];

    /// <remarks>It has a conversation of its own, so the student can go on asking meanwhile.</remarks>
    public async Task<AiTestResult> TestAsync(AiChoice choice, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct, _closing.Token);
        patience.CancelAfter(TestLimit);
        try
        {
            var connection = Allowed(choice.ConnectionId);

            // The student's own words have nothing to do with a test, so they are not sent.
            var instructions = Instructions.For(settings.Current with { Preferences = [] }, TestPicture.Width, TestPicture.Height);
            await using var conversation = await connection.StartAsync(new(instructions, choice.Model), patience.Token);

            var clock = Stopwatch.StartNew();
            TimeSpan? first = null;
            var parser = new ScriptParser();
            var answer = new List<ScriptCommand>();
            await foreach (var piece in conversation.SendAsync(new(TestPicture.Question, TestPicture.Image()), patience.Token))
            {
                answer.AddRange(parser.Feed(piece));
                first ??= answer.Count > 0 ? clock.Elapsed : null;
            }

            answer.AddRange(parser.Complete());
            return answer.Count > 0
                ? new(true, TestPicture.Right(answer) >= RightForGood, first ?? clock.Elapsed, null)
                : new(false, false, clock.Elapsed, "Its answer could not be read.");
        }
        catch (AiException e)
        {
            return new(false, false, TimeSpan.Zero, e.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_closing.IsCancellationRequested)
        {
            return new(false, false, TimeSpan.Zero, "It took too long to answer.");
        }
    }

    /// <summary>
    /// Ends both conversations and forgets what was asked and said. During an answer it waits for its end. If there is no
    /// time for that, all of it is still forgotten before anything else is sent.
    /// </summary>
    public async Task ForgetAsync(CancellationToken ct)
    {
        _mustForget = true;
        await Interlocked.Exchange(ref _gettingReady, new()).CancelAsync();
        await _oneAtATime.WaitAsync(ct);
        try
        {
            await ForgetIfAskedAsync();
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();
        if (await _oneAtATime.WaitAsync(ClosingLimit))
        {
            await CloseAsync();
            _oneAtATime.Release();
        }
    }

    /// <summary>The conversation for the next question: the one we have, or a new one if that will not do.</summary>
    private async Task<Talk> ReadyAsync(bool forBoard, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = settings.Current;
        var choice = now.Ai(forBoard);
        IAiConnection connection;
        try
        {
            connection = Allowed(choice.ConnectionId);
        }
        catch (AiException)
        {
            // Nothing stays open with an AI that is no longer allowed.
            await CloseAsync();
            throw;
        }

        var wanted = new Wanted(choice, choice.ConnectionId == ConnectionIds.Api ? now.ApiAddress : null, now.Level, now.Language, now.Preferences);
        if (_talks.TryGetValue(forBoard, out var talk) && talk.Wanted == wanted && talk.Conversation.Remembers && talk.Pictures < MostPictures)
        {
            return talk;
        }

        await CloseAsync(forBoard);
        var instructions = forBoard ? Instructions.ForBoard(now, _size.Width, _size.Height) : Instructions.For(now, _size.Width, _size.Height);
        return _talks[forBoard] = new(await connection.StartAsync(new(instructions, choice.Model), ct), wanted, _size);
    }

    private async Task ForgetIfAskedAsync()
    {
        if (_mustForget)
        {
            _mustForget = false;
            _memory.Clear();
            await CloseAsync();
        }
    }

    private async Task CloseAsync()
    {
        await CloseAsync(false);
        await CloseAsync(true);
    }

    private async Task CloseAsync(bool forBoard)
    {
        if (_talks.Remove(forBoard, out var old))
        {
            await old.Conversation.DisposeAsync();
        }
    }

    private IAiConnection Allowed(string id) =>
        !AgeRules.Allowed(settings.Current.Age).Contains(id)
            ? throw new AiException(AiFailure.NotInstalled, "not available for this age")
            : connections.FirstOrDefault(c => c.Id == id)
                ?? throw new AiException(AiFailure.NotInstalled, $"There is no AI called '{id}'.");

    private void Log(string message)
    {
        if (log is null)
        {
            Trace.TraceWarning(message);
        }
        else
        {
            log(message);
        }
    }

    /// <summary>What a conversation is told once, at its start.</summary>
    private sealed record Wanted(AiChoice Choice, string? Address, Level Level, AnswerLanguage Language, IReadOnlyList<string> Preferences);

    private sealed class Talk(IAiConversation conversation, Wanted wanted, (int Width, int Height) size)
    {
        public IAiConversation Conversation => conversation;

        public Wanted Wanted => wanted;

        /// <summary>The size of the picture that its instructions name.</summary>
        public (int Width, int Height) Size => size;

        public int Pictures { get; set; }

        /// <summary>The number of the last exchange in the memory that it knows. 0 for a new one.</summary>
        public int KnowsUpTo { get; set; }

        /// <summary>The boards on which it knows all that was said.</summary>
        public HashSet<Guid> Boards { get; } = [];

        public Guid? LastBoard { get; set; }

        public int Starts => (conversation as ICountsStarts)?.Starts ?? 0;
    }
}
