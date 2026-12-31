using System.Diagnostics;
using System.Text.Json;
using Sarv.AI.Codex;
using Sarv.AI.Programs;
using Sarv.Core.Ai;

namespace Sarv.AI.Tests;

public class CodexConversationTests
{
    private static readonly AiTurn Question = new("Where is the nucleus?", new([1, 2, 3], 10, 20));
    private static readonly AiTurn Next = new("And the vacuole?", null);

    private static CancellationToken Now => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Text_arrives_in_pieces_in_order()
    {
        await using var c = Conversation(new FakeCodex(FakeCodex.Turns("normal")));
        var pieces = await All(c.SendAsync(Question, Now));
        Assert.True(pieces.Count > 1);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(pieces));
    }

    [Fact]
    public async Task The_picture_goes_in_the_message_before_the_question()
    {
        var codex = new FakeCodex(FakeCodex.Turns("normal"));
        await using var c = Conversation(codex);
        await All(c.SendAsync(Question, Now));
        var turn = Assert.Single(codex.Requests("turn/start")).GetProperty("params");
        var input = turn.GetProperty("input");
        Assert.Equal(("image", "data:image/png;base64,AQID"), (Text(input[0], "type"), Text(input[0], "url")));
        Assert.Equal(("text", "Where is the nucleus?"), (Text(input[1], "type"), Text(input[1], "text")));
        Assert.Equal(("low", "none"), (Text(turn, "effort"), Text(turn, "summary")));
    }

    /// <summary>What the student set up for Codex itself must not change the answers, and nothing may be kept.</summary>
    [Fact]
    public async Task The_talk_is_kept_apart_from_the_students_own_settings()
    {
        var codex = new FakeCodex(FakeCodex.Turns("normal"));
        await using var c = Conversation(codex);
        await All(c.SendAsync(Question, Now));
        Assert.True(codex.Requests("initialize").Single().GetProperty("params").GetProperty("capabilities").GetProperty("experimentalApi").GetBoolean());
        var thread = Assert.Single(codex.Requests("thread/start")).GetProperty("params");
        Assert.Equal(JsonValueKind.True, thread.GetProperty("isolatedDynamicTools").ValueKind);
        Assert.Equal(JsonValueKind.True, thread.GetProperty("ephemeral").ValueKind);
        Assert.Equal((0, 0), (thread.GetProperty("dynamicTools").GetArrayLength(), thread.GetProperty("environments").GetArrayLength()));
        Assert.Equal(("read-only", "never"), (Text(thread, "sandbox"), Text(thread, "approvalPolicy")));
        Assert.Equal(("openai", "m", "default"), (Text(thread, "modelProvider"), Text(thread, "model"), Text(thread, "serviceTier")));
        Assert.Equal("Teach.", Text(thread, "developerInstructions"));
    }

    /// <summary>The switch is marked experimental, so an update may change it.</summary>
    [Theory]
    [InlineData("""{"id":"thread/start","result":{"instructionSources":[],"thread":{"id":"t"}}}""")]
    [InlineData("""{"id":"thread/start","result":{"isolatedDynamicTools":false,"instructionSources":[],"thread":{"id":"t"}}}""")]
    [InlineData("""{"id":"thread/start","result":{"isolatedDynamicTools":true,"instructionSources":["C:\\AGENTS.md"],"thread":{"id":"t"}}}""")]
    [InlineData("""{"id":"thread/start","error":{"code":-32600,"message":"unknown field"}}""")]
    public async Task Nothing_is_asked_when_Codex_does_not_keep_the_talk_apart(string answer)
    {
        var codex = new FakeCodex(FakeCodex.Turns("normal")) { Thread = answer };
        await using var c = Conversation(codex);
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.Unknown, e.Failure);
        Assert.Empty(codex.Requests("turn/start"));
        Assert.True(codex.Disposed);
    }

    [Fact]
    public async Task A_second_question_uses_the_same_process_and_talk()
    {
        var started = 0;
        var codex = new FakeCodex(FakeCodex.Turns("two-turns"));
        await using var c = Conversation(() =>
        {
            started++;
            return codex;
        });
        var first = string.Concat(await All(c.SendAsync(Question, Now)));
        var second = string.Concat(await All(c.SendAsync(Next, Now)));
        Assert.Equal((1, 1), (started, codex.Requests("thread/start").Count()));
        Assert.Contains("ucleus", first);
        Assert.Contains("acuole", second);
        Assert.DoesNotContain("acuole", first);
    }

    [Theory]
    [InlineData("signed-out", AiFailure.SignedOut)]
    [InlineData("usage-limit", AiFailure.UsageLimit)]
    [InlineData("offline", AiFailure.Offline)]
    [InlineData("no-network", AiFailure.Offline)]
    [InlineData("length", AiFailure.Stopped)]
    [InlineData("refused", AiFailure.Refused)]
    public async Task Failures_are_named(string recording, AiFailure failure)
    {
        // The recordings of a failed connection have no end, so only a reason given early can end the wait.
        await using var c = Conversation(new FakeCodex(FakeCodex.Turns(recording)));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(failure, e.Failure);
    }

    [Theory]
    [InlineData("\"unauthorized\"", AiFailure.SignedOut)]
    [InlineData("\"rateLimitExceeded\"", AiFailure.UsageLimit)]
    [InlineData("\"organizationSpendLimitExceeded\"", AiFailure.UsageLimit)]
    [InlineData("\"cyberPolicy\"", AiFailure.Refused)]
    [InlineData("\"serverOverloaded\"", AiFailure.Unknown)]
    [InlineData("{\"httpConnectionFailed\":{\"httpStatusCode\":null}}", AiFailure.Offline)]
    [InlineData("{\"httpConnectionFailed\":{\"httpStatusCode\":503}}", AiFailure.Unknown)]
    [InlineData("null", AiFailure.Unknown)]
    [InlineData("{\"somethingNew\":3}", AiFailure.Unknown)]
    public async Task Codex_names_its_failures(string info, AiFailure failure)
    {
        await using var c = Conversation(new FakeCodex([Started, Ended("failed", "{\"message\":\"Its own words.\",\"codexErrorInfo\":" + info + "}")]));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal((failure, "Its own words."), (e.Failure, e.Message));
    }

    [Fact]
    public async Task The_providers_own_words_are_passed_on()
    {
        await using var c = Conversation(new FakeCodex(FakeCodex.Turns("usage-limit")));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Contains("try again at Jan 1st", e.Message);
    }

    /// <summary>Codex would ask again by itself and give the answer from its beginning, so it would be drawn twice.</summary>
    [Fact]
    public async Task An_answer_that_breaks_off_is_not_repeated()
    {
        var codex = new FakeCodex([FakeCodex.Turns("broken")[0], FakeCodex.Turns("normal")[0]]);
        await using var c = Conversation(codex);
        var heard = new List<string>();
        var e = await Assert.ThrowsAsync<AiException>(() => Hear(c.SendAsync(Question, Now), heard));
        Assert.Equal(AiFailure.Offline, e.Failure);
        Assert.Single(string.Concat(heard).Split('\n'), l => l.Contains("say", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("item/commandExecution/requestApproval", """{"decision":"decline"}""")]
    [InlineData("item/fileChange/requestApproval", """{"decision":"decline"}""")]
    [InlineData("item/permissions/requestApproval", """{"permissions":{}}""")]
    [InlineData("item/tool/requestUserInput", """{"answers":{}}""")]
    [InlineData("mcpServer/elicitation/request", """{"action":"decline"}""")]
    [InlineData("item/tool/call", """{"contentItems":[],"success":false}""")]
    [InlineData("execCommandApproval", """{"decision":{"denied":{"rejection":"Not allowed."}}}""")]
    [InlineData("applyPatchApproval", """{"decision":{"denied":{"rejection":"Not allowed."}}}""")]
    [InlineData("something/added/later", null)]
    public async Task A_request_to_run_something_is_refused(string method, string? refusal)
    {
        var turn = FakeCodex.Turns("normal")[0];
        var request = "{\"id\":\"r-1\",\"method\":\"" + method + "\",\"params\":{\"command\":\"del *\"}}";
        var codex = new FakeCodex([turn[0], request, .. turn[1..]]);
        await using var c = Conversation(codex);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
        var reply = codex.Written.Single(w => !w.TryGetProperty("method", out _));
        Assert.Equal("r-1", Text(reply, "id"));
        if (refusal is null)
        {
            Assert.True(reply.TryGetProperty("error", out _));
        }
        else
        {
            Assert.Equal(refusal, reply.GetProperty("result").GetRawText());
        }
    }

    [Fact]
    public async Task An_early_exit_is_reported_and_the_next_question_works()
    {
        var processes = new Queue<FakeCodex>([
            new FakeCodex(UpToPiece(3)) { ExitsAtEnd = true },
            new FakeCodex(FakeCodex.Turns("normal")),
        ]);
        await using var c = Conversation(processes.Dequeue);
        var heard = new List<string>();
        var e = await Assert.ThrowsAsync<AiException>(() => Hear(c.SendAsync(Question, Now), heard));
        Assert.Equal((AiFailure.Unknown, 3), (e.Failure, heard.Count));
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
        Assert.Empty(processes);
    }

    [Fact]
    public async Task Cancelling_interrupts_and_the_next_question_works()
    {
        var codex = new FakeCodex(FakeCodex.Turns("interrupted")[0].TakeWhile(l => !l.Contains("turn/interrupt")).ToArray(), FakeCodex.Turns("two-turns")[1])
        {
            AfterInterrupt = [.. FakeCodex.Turns("interrupted")[0].SkipWhile(l => !l.Contains("turn/interrupt"))],
        };
        var started = 0;
        await using var c = Conversation(() =>
        {
            started++;
            return codex;
        });
        using var stop = new CancellationTokenSource();
        var heard = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var piece in c.SendAsync(Question, stop.Token))
            {
                if (++heard == 3)
                {
                    stop.Cancel();
                }
            }
        });

        var interrupt = Assert.Single(codex.Requests("turn/interrupt")).GetProperty("params");
        var running = JsonDocument.Parse(FakeCodex.Turns("interrupted")[0][0]).RootElement.GetProperty("result").GetProperty("turn");
        Assert.Equal(Text(running, "id"), Text(interrupt, "turnId"));
        var next = string.Concat(await All(c.SendAsync(Next, Now)));
        Assert.Contains("acuole", next);
        Assert.DoesNotContain("ucleus", next);
        Assert.Equal((3, 1), (heard, started));
    }

    [Fact]
    public async Task Leaving_the_answer_early_also_interrupts()
    {
        var codex = new FakeCodex(UpToPiece(3), FakeCodex.Turns("two-turns")[1])
        {
            AfterInterrupt = ["""{"id":"turn/interrupt","result":{}}""", Ended("interrupted", "null")],
        };
        await using var c = Conversation(codex);
        await foreach (var _ in c.SendAsync(Question, Now))
        {
            break;
        }

        Assert.Contains("acuole", string.Concat(await All(c.SendAsync(Next, Now))));
        Assert.True(c.Remembers);
    }

    [Fact]
    public async Task A_process_that_ignores_the_interrupt_is_replaced()
    {
        var stuck = new FakeCodex(UpToPiece(3));
        var processes = new Queue<FakeCodex>([stuck, new FakeCodex(FakeCodex.Turns("normal"))]);
        await using var c = Conversation(processes.Dequeue, TimeSpan.FromMilliseconds(50));
        await foreach (var _ in c.SendAsync(Question, Now))
        {
            break;
        }

        Assert.True(stuck.Disposed);
        Assert.Equal(1, c.Starts);
        Assert.False(c.Remembers);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task Cancelling_before_Codex_took_the_question_works()
    {
        var silent = new FakeCodex();
        var processes = new Queue<FakeCodex>([silent, new FakeCodex(FakeCodex.Turns("normal"))]);
        await using var c = Conversation(processes.Dequeue, TimeSpan.FromMilliseconds(50));
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => All(c.SendAsync(Question, stop.Token)));
        Assert.True(silent.Disposed);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task Remembers_is_false_after_the_process_ended()
    {
        var processes = new Queue<FakeCodex>([
            new FakeCodex(FakeCodex.Turns("two-turns")) { ExitsAtEnd = true },
            new FakeCodex(FakeCodex.Turns("normal")),
        ]);
        await using var c = Conversation(processes.Dequeue);
        Assert.Equal(2, c.Starts);
        Assert.True(c.Remembers);
        await All(c.SendAsync(Question, Now));
        Assert.True(c.Remembers);
        await All(c.SendAsync(Next, Now));
        for (var i = 0; i < 200 && c.Remembers; i++)
        {
            await Task.Delay(5, Now);
        }

        Assert.False(c.Remembers);
        await All(c.SendAsync(Question, Now));
        Assert.True(c.Remembers);
    }

    /// <summary>A talk that has grown too long can only be started again.</summary>
    [Fact]
    public async Task A_full_talk_is_forgotten()
    {
        var processes = new Queue<FakeCodex>([
            new FakeCodex([Started, Ended("failed", """{"message":"Full.","codexErrorInfo":"contextWindowExceeded"}""")]),
            new FakeCodex(FakeCodex.Turns("normal")),
        ]);
        await using var c = Conversation(processes.Dequeue);
        await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.False(c.Remembers);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task After_signed_out_the_next_question_starts_afresh()
    {
        var processes = new Queue<FakeCodex>([new FakeCodex(FakeCodex.Turns("signed-out")), new FakeCodex(FakeCodex.Turns("normal"))]);
        await using var c = Conversation(processes.Dequeue);
        await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task A_program_that_ends_at_once_is_reported_with_its_own_words()
    {
        await using var c = Conversation(() => Program("echo unexpected argument --disable 1>&2 & exit 2"));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.Unknown, e.Failure);
        Assert.Contains("unexpected argument --disable", e.Message);
    }

    [Fact]
    public async Task A_program_that_never_gets_ready_is_given_up()
    {
        var clock = Stopwatch.StartNew();
        await using var c = new CodexConversation(() => Program("ping -n 20 127.0.0.1 >nul"), new("Teach.", "m"), ".", readyWait: TimeSpan.FromMilliseconds(300));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.Unknown, e.Failure);
        Assert.InRange(clock.ElapsedMilliseconds, 0, 5000);
    }

    [Fact]
    public async Task A_program_that_was_removed_is_reported()
    {
        await using var c = Conversation(() => new JsonLineProcess(new(@"C:\not\there\codex.exe")));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.NotInstalled, e.Failure);
    }

    [Fact]
    public async Task Closing_during_an_answer_ends_it_with_a_reason()
    {
        var c = Conversation(new FakeCodex(UpToPiece(3)));
        var heard = 0;
        await Assert.ThrowsAsync<AiException>(async () =>
        {
            await foreach (var _ in c.SendAsync(Question, Now))
            {
                if (++heard == 3)
                {
                    await c.DisposeAsync();
                }
            }
        });
    }

    /// <summary>Otherwise the last line of one and the first of the next would be read as one.</summary>
    [Fact]
    public async Task Two_messages_in_one_answer_are_on_lines_of_their_own()
    {
        static string Piece(string item, string text) => $$$"""{"method":"item/agentMessage/delta","params":{"itemId":"{{{item}}}","delta":"{{{text}}}"}}""";
        await using var c = Conversation(new FakeCodex([Started, Piece("a", "One"), Piece("a", " more"), Piece("b", "Two"), Ended("completed", "null")]));
        Assert.Equal("One more\nTwo", string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task Lines_that_are_not_understood_are_passed_over()
    {
        var turn = FakeCodex.Turns("normal")[0];
        var codex = new FakeCodex([turn[0], "not json", "[]", "3", """{"method":5}""", """{"id":77,"result":{}}""", .. turn[1..]]);
        await using var c = Conversation(codex);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    private const string Started = """{"id":"turn/start","result":{"turn":{"id":"t-1"}}}""";

    private static string Ended(string status, string error) =>
        "{\"method\":\"turn/completed\",\"params\":{\"turn\":{\"id\":\"t-1\",\"status\":\"" + status + "\",\"error\":" + error + "}}}";

    private static JsonLineProcess Program(string command) =>
        new(new(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", command]));

    private static CodexConversation Conversation(FakeCodex codex) => Conversation(() => codex);

    private static CodexConversation Conversation(Func<IJsonLineProcess> start, TimeSpan? interruptWait = null) =>
        new(start, new("Teach.", "m"), "empty", interruptWait);

    /// <summary>The answer as Codex repeats it whole when it is finished.</summary>
    private static string RecordedAnswer(string name) => FakeCodex.Turns(name)[0]
        .Select(l => JsonDocument.Parse(l).RootElement)
        .Where(l => l.TryGetProperty("method", out var m) && m.GetString() == "item/completed")
        .Select(l => l.GetProperty("params").GetProperty("item"))
        .Single(i => Text(i, "type") == "agentMessage").GetProperty("text").GetString()!;

    private static string[] UpToPiece(int count)
    {
        var lines = FakeCodex.Turns("normal")[0];
        var last = lines.Index().Where(l => l.Item.Contains("item/agentMessage/delta")).ElementAt(count - 1).Index;
        return lines[..(last + 1)];
    }

    private static string? Text(JsonElement o, string name) => o.GetProperty(name).GetString();

    private static async Task Hear(IAsyncEnumerable<string> pieces, List<string> heard)
    {
        await foreach (var piece in pieces)
        {
            heard.Add(piece);
        }
    }

    private static async Task<List<string>> All(IAsyncEnumerable<string> pieces)
    {
        var all = new List<string>();
        await Hear(pieces, all);
        return all;
    }
}
