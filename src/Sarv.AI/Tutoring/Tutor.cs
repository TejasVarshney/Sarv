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
/// Asks the AI the student chose. It keeps one conversation as long as it can, and tells a new one what was said
/// before.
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
    private (int Width, int Height) _size = (1568, 980);
    private Talk? _talk;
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
    public async Task PrepareAsync(CancellationToken ct)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, _closing.Token, Volatile.Read(ref _gettingReady).Token);
        await _oneAtATime.WaitAsync(either.Token);
        try
        {
            await ForgetIfAskedAsync();
            await ReadyAsync(either.Token);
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
            var talk = await ReadyAsync(either.Token);

            var getsSummary = !talk.KnowsBefore;
            var text = Wording.Of(question, talk.Size == _size ? null : _size, getsSummary ? _memory.Summary() : null, _memory);

            var parser = new ScriptParser();
            var said = new List<string>();
            var (hasCommands, isWhole) = (false, false);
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
                talk.KnowsBefore = isWhole && (getsSummary || talk.Starts == starts);
                if (hasCommands)
                {
                    _memory.Add(question.Text, question.GoesOn, said, isWhole);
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
            var instructions = Instructions.For(settings.Current, TestPicture.Width, TestPicture.Height);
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
    /// Ends the conversation and forgets what was asked and said. During an answer it waits for its end. If there is no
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
    private async Task<Talk> ReadyAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = settings.Current;
        IAiConnection connection;
        try
        {
            connection = Allowed(now.Quick.ConnectionId);
        }
        catch (AiException)
        {
            await CloseAsync();
            throw;
        }

        var wanted = new Wanted(now.Quick, now.Quick.ConnectionId == ConnectionIds.Api ? now.ApiAddress : null, now.Level, now.Language);
        if (_talk is { } talk && talk.Wanted == wanted && talk.Conversation.Remembers && talk.Pictures < MostPictures)
        {
            return talk;
        }

        await CloseAsync();
        var options = new AiOptions(Instructions.For(now, _size.Width, _size.Height), now.Quick.Model);
        return _talk = new(await connection.StartAsync(options, ct), wanted, _size) { KnowsBefore = _memory.IsEmpty };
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
        if (_talk is { } old)
        {
            _talk = null;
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
    private sealed record Wanted(AiChoice Choice, string? Address, Level Level, AnswerLanguage Language);

    private sealed class Talk(IAiConversation conversation, Wanted wanted, (int Width, int Height) size)
    {
        public IAiConversation Conversation => conversation;

        public Wanted Wanted => wanted;

        /// <summary>The size of the picture that its instructions name.</summary>
        public (int Width, int Height) Size => size;

        public int Pictures { get; set; }

        /// <summary>Whether it knows what was said before the next question.</summary>
        public bool KnowsBefore { get; set; }

        public int Starts => (conversation as ICountsStarts)?.Starts ?? 0;
    }
}
