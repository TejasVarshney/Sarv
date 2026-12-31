using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Sarv.AI.Programs;
using Sarv.Core.Ai;

namespace Sarv.AI.Codex;

/// <summary>
/// One talk with Codex, in a process kept running between questions. If the process ends, the next question starts a
/// new one, which does not remember the earlier questions.
/// </summary>
/// <param name="folder">Where Codex runs. There must be nothing in it.</param>
internal sealed class CodexConversation(
    Func<IJsonLineProcess> start,
    AiOptions options,
    string folder,
    TimeSpan? interruptWait = null,
    TimeSpan? readyWait = null,
    Action? cleanUp = null) : IAiConversation, ICountsStarts
{
    /// <summary>Codex mentions a failed connection only after its own first tries.</summary>
    private const int RetriesBeforeGivingUp = 2;

    private readonly TimeSpan _interruptWait = interruptWait ?? TimeSpan.FromSeconds(2);
    private readonly TimeSpan _readyWait = readyWait ?? TimeSpan.FromSeconds(20);
    private volatile CodexProcess? _codex;
    private string _talk = "";
    private int _busy;
    private volatile bool _wasAsked;
    private volatile bool _closed;

    public bool Remembers => !_wasAsked || _codex is { HasEnded: false };

    public int Starts { get; private set; }

    /// <summary>Starts Codex and opens the talk now, so the first question does not have to wait for it.</summary>
    /// <exception cref="AiException">It cannot be started.</exception>
    public async Task WarmUpAsync(CancellationToken ct) => await ReadyAsync(ct);

    public async IAsyncEnumerable<string> SendAsync(AiTurn turn, [EnumeratorCancellation] CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            throw new InvalidOperationException("Ask one question at a time.");
        }

        var question = new Asked();
        try
        {
            var codex = await AskAsync(turn, question, ct);
            string? item = null;
            var retries = 0;
            while (!question.IsOver)
            {
                switch (await codex.NextAsync(ct))
                {
                    case CodexMessage.Reply reply when reply.Id == question.Request:
                        question.Turn = TurnOf(reply);
                        if (reply.Error is { } refusal)
                        {
                            question.IsOver = true;
                            throw new AiException(AiFailure.Unknown, refusal);
                        }

                        break;
                    case CodexMessage.TextPiece piece:
                        var isNext = item is not null && item != piece.Item;
                        item = piece.Item;
                        yield return isNext ? "\n" + piece.Text : piece.Text;
                        break;
                    case CodexMessage.Retrying retry when item is not null || ++retries >= RetriesBeforeGivingUp || IsNoNetwork(retry):
                        // What was said already would come again from its beginning. Stopping the process is quicker
                        // than waiting for it to stop trying, and a new one notices when the student has signed in again.
                        question.IsOver = true;
                        await StopAsync();
                        throw new AiException(retry.Because, retry.Said);
                    case CodexMessage.Finished finished:
                        question.IsOver = true;
                        if (finished.IsFull || finished.Failure == AiFailure.SignedOut)
                        {
                            await StopAsync();
                        }

                        if (finished.Failure is { } failure)
                        {
                            throw new AiException(failure, finished.Said);
                        }

                        break;
                    case null:
                        question.IsOver = true;
                        var ended = await codex.EndedAsync();
                        await StopAsync();
                        throw ended;
                }
            }
        }
        finally
        {
            if (!question.IsOver)
            {
                await InterruptAsync(question);
            }

            Volatile.Write(ref _busy, 0);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _closed = true;
        await StopAsync();
        cleanUp?.Invoke();
    }

    private static bool IsNoNetwork(CodexMessage.Retrying retry) =>
        retry.Because == AiFailure.Offline && retry.Said.StartsWith("Connection failed", StringComparison.Ordinal);

    /// <summary>Hands over the question and returns the process that took it.</summary>
    private async Task<CodexProcess> AskAsync(AiTurn turn, Asked question, CancellationToken ct)
    {
        for (var firstTry = true; ; firstTry = false)
        {
            var codex = await ReadyAsync(ct);
            var input = new List<object>();
            if (turn.Image is { } image)
            {
                // In the message itself, so that no picture is ever written to the disk.
                input.Add(new { type = "image", url = $"data:image/png;base64,{Convert.ToBase64String(image.Png)}" });
            }

            input.Add(new { type = "text", text = turn.Text });
            try
            {
                question.Request = await codex.SendAsync("turn/start", new { threadId = _talk, effort = "low", summary = "none", input }, ct);
                _wasAsked = true;
                return codex;
            }
            catch (OperationCanceledException)
            {
                // Half a question may have been handed over, which would spoil the next one.
                question.IsOver = true;
                await StopAsync();
                throw;
            }
            catch (IOException)
            {
                // It may have ended just now, before we noticed. A new one gets one try.
                var ended = await codex.EndedAsync();
                await StopAsync();
                if (!firstTry)
                {
                    question.IsOver = true;
                    throw ended;
                }
            }
        }
    }

    private async Task<CodexProcess> ReadyAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ct.ThrowIfCancellationRequested();
        if (_codex is { HasEnded: true })
        {
            await StopAsync();
        }

        if (_codex is { } running)
        {
            return running;
        }

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(_readyWait);
        CodexProcess? codex = null;
        try
        {
            codex = _codex = new(start());
            Starts++;
            await codex.OpenAsync(patience.Token);
            _talk = ReadTalk(await codex.AskAsync("thread/start", Talk(), patience.Token));
            return codex;
        }
        catch (Win32Exception e)
        {
            throw new AiException(ProgramStart.Failure(e), $"Codex could not be started. {e.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await StopAsync();
            throw new AiException(AiFailure.Unknown, "Codex does not get ready.");
        }
        catch (IOException)
        {
            var ended = await codex!.EndedAsync();
            await StopAsync();
            throw ended;
        }
        catch
        {
            await StopAsync();
            throw;
        }
    }

    private object Talk() => new
    {
        // No tools, no tool servers, no AGENTS.md and none of the student's own instructions.
        isolatedDynamicTools = true,
        dynamicTools = Array.Empty<object>(),
        environments = Array.Empty<object>(),

        cwd = folder,
        sandbox = "read-only",
        approvalPolicy = "never",
        ephemeral = true,

        // What is left out here would come from the student's settings.
        model = options.Model,
        modelProvider = "openai",
        serviceTier = "default",

        // Codex sends the first of these twice, so the long text goes in the second.
        baseInstructions = "Follow the instructions you are given.",
        developerInstructions = options.Instructions,
    };

    /// <summary>The id of the new talk, once it is sure that it was kept apart from the student's own settings.</summary>
    private static string ReadTalk(JsonElement reply)
    {
        var isApart = reply.TryGetProperty("isolatedDynamicTools", out var apart) && apart.ValueKind == JsonValueKind.True
            && reply.TryGetProperty("instructionSources", out var sources) && sources.ValueKind == JsonValueKind.Array && sources.GetArrayLength() == 0;
        return isApart && reply.TryGetProperty("thread", out var thread) && thread.TryGetProperty("id", out var id) && id.GetString() is { } talk
            ? talk
            : throw new AiException(AiFailure.Unknown, "This version of Codex cannot be used without your own Codex settings changing the answers.");
    }

    /// <summary>
    /// Stops the current answer and reads what is left of it. A question sent before its end would be taken as part
    /// of the old one.
    /// </summary>
    private async Task InterruptAsync(Asked question)
    {
        if (_codex is not { } codex)
        {
            return;
        }

        try
        {
            using var patience = new CancellationTokenSource(_interruptWait);
            int? interrupt = null;
            for (bool taken = false, finished = false; !(finished && (taken || interrupt is null));)
            {
                if (interrupt is null && !finished && question.Turn is { } turn)
                {
                    interrupt = await codex.SendAsync("turn/interrupt", new { threadId = _talk, turnId = turn }, patience.Token);
                }

                var message = await codex.NextAsync(patience.Token);
                if (message is CodexMessage.Reply reply)
                {
                    taken |= reply.Id == interrupt;
                    if (reply.Id == question.Request)
                    {
                        question.Turn = TurnOf(reply);
                        finished |= question.Turn is null; // it never began
                    }
                }

                finished |= message is CodexMessage.Finished;
                if (message is null)
                {
                    await StopAsync();
                    return;
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException)
        {
            await StopAsync();
        }
    }

    private static string? TurnOf(CodexMessage.Reply reply) =>
        reply.Error is null && reply.Result.TryGetProperty("turn", out var turn) && turn.TryGetProperty("id", out var id) ? id.GetString() : null;

    private async Task StopAsync()
    {
        if (_codex is { } codex)
        {
            _codex = null;
            await codex.DisposeAsync();
        }
    }

    /// <summary>What is known about the question being answered.</summary>
    private sealed class Asked
    {
        /// <summary>The number of the request that carried it.</summary>
        public int? Request { get; set; }

        /// <summary>Codex's id for the answer, once it has taken the question.</summary>
        public string? Turn { get; set; }

        public bool IsOver { get; set; }
    }
}
