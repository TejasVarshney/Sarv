using System.Diagnostics;
using System.Text.Json;
using Sarv.AI.ClaudeCode;
using Sarv.AI.Programs;
using Sarv.Core.Ai;

namespace Sarv.AI.Tests;

public class ClaudeCodeConversationTests
{
    private static CancellationToken Now => TestContext.Current.CancellationToken;

    /// <summary>What Claude Code really answers to an interrupt.</summary>
    private static readonly string InterruptTaken = FakeProcess.Recording("interrupted").First(l => l.Contains("\"control_response\""));
    private static readonly string Interrupted = FakeProcess.Turns("interrupted")[0][^1];

    private static readonly AiTurn Question = new("Where is the nucleus?", new([1, 2, 3], 10, 20));

    [Fact]
    public async Task Text_arrives_in_pieces_in_order()
    {
        await using var c = Conversation(new FakeProcess(FakeProcess.Recording("normal")));
        var pieces = await All(c.SendAsync(Question, Now));
        Assert.True(pieces.Count > 1);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(pieces));
    }

    [Fact]
    public async Task The_picture_is_sent_before_the_question()
    {
        var process = new FakeProcess(FakeProcess.Recording("normal"));
        await using var c = Conversation(process);
        await All(c.SendAsync(Question, Now));
        var line = Assert.Single(process.Written);
        Assert.DoesNotContain('\n', line);
        var content = JsonDocument.Parse(line).RootElement.GetProperty("message").GetProperty("content");
        Assert.Equal("image", content[0].GetProperty("type").GetString());
        Assert.Equal("AQID", content[0].GetProperty("source").GetProperty("data").GetString());
        Assert.Equal("Where is the nucleus?", content[1].GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_question_without_a_picture_is_only_text()
    {
        var process = new FakeProcess(FakeProcess.Recording("normal"));
        await using var c = Conversation(process);
        await All(c.SendAsync(new("यह क्या है?", null), Now));
        var content = JsonDocument.Parse(process.Written[0]).RootElement.GetProperty("message").GetProperty("content");
        Assert.Equal("यह क्या है?", Assert.Single(content.EnumerateArray()).GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_second_question_uses_the_same_process()
    {
        var started = 0;
        await using var c = new ClaudeCodeConversation(() =>
        {
            started++;
            return new FakeProcess(FakeProcess.Turns("two-turns"));
        });
        var first = string.Concat(await All(c.SendAsync(Question, Now)));
        var second = string.Concat(await All(c.SendAsync(new("And the vacuole?", null), Now)));
        Assert.Equal(1, started);
        Assert.Contains("ucleus", first);
        Assert.Contains("acuole", second);
        Assert.DoesNotContain("acuole", first);
    }

    [Theory]
    [InlineData("signed-out", AiFailure.SignedOut)]
    [InlineData("usage-limit", AiFailure.UsageLimit)]
    [InlineData("offline", AiFailure.Offline)]
    public async Task Failures_are_named(string recording, AiFailure failure)
    {
        await using var c = Conversation(new FakeProcess(FakeProcess.Recording(recording)));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(failure, e.Failure);
    }

    [Theory]
    [InlineData("refusal", AiFailure.Refused)]
    [InlineData("max_tokens", AiFailure.Stopped)]
    public async Task An_answer_that_ends_badly_is_reported(string stopReason, AiFailure failure)
    {
        var result = $$"""{"type":"result","subtype":"success","is_error":false,"result":"","stop_reason":"{{stopReason}}"}""";
        await using var c = Conversation(new FakeProcess([result]));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(failure, e.Failure);
    }

    [Fact]
    public async Task The_provider_s_own_words_are_passed_on()
    {
        await using var c = Conversation(new FakeProcess(FakeProcess.Recording("usage-limit")));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Contains("resets 3pm", e.Message);
    }

    [Fact]
    public async Task An_early_exit_is_reported_and_the_next_question_works()
    {
        var cutOff = UpToTextPiece(3);
        var processes = new Queue<FakeProcess>([
            new FakeProcess(cutOff) { ExitsAtEnd = true },
            new FakeProcess(FakeProcess.Recording("normal")),
        ]);
        await using var c = new ClaudeCodeConversation(processes.Dequeue);

        var heard = new List<string>();
        var e = await Assert.ThrowsAsync<AiException>(async () =>
        {
            await foreach (var piece in c.SendAsync(Question, Now))
            {
                heard.Add(piece);
            }
        });
        Assert.Equal(AiFailure.Unknown, e.Failure);
        Assert.Equal(3, heard.Count);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
        Assert.Empty(processes);
    }

    [Fact]
    public async Task Cancelling_interrupts_and_the_next_question_works()
    {
        var late = FakeProcess.Recording("normal")[UpToTextPiece(3).Length..^1];
        var process = new FakeProcess(UpToTextPiece(3), [InterruptTaken, .. late, Interrupted], FakeProcess.Turns("two-turns")[1]);
        var started = 0;
        await using var c = new ClaudeCodeConversation(() =>
        {
            started++;
            return process;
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

        var request = JsonDocument.Parse(process.Written[1]).RootElement;
        Assert.Equal("control_request", request.GetProperty("type").GetString());
        Assert.Equal("interrupt", request.GetProperty("request").GetProperty("subtype").GetString());

        var next = string.Concat(await All(c.SendAsync(new("And the vacuole?", null), Now)));
        Assert.Contains("acuole", next);
        Assert.DoesNotContain("ucleus", next);
        Assert.Equal((3, 1), (heard, started));
    }

    [Fact]
    public async Task Leaving_the_answer_early_also_interrupts()
    {
        var process = new FakeProcess(UpToTextPiece(3), [InterruptTaken, Interrupted], FakeProcess.Turns("two-turns")[1]);
        await using var c = Conversation(process);
        await foreach (var _ in c.SendAsync(Question, Now))
        {
            break;
        }

        Assert.Contains("acuole", string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task A_process_that_ignores_the_interrupt_is_replaced()
    {
        var stuck = new FakeProcess(UpToTextPiece(3));
        var processes = new Queue<FakeProcess>([stuck, new FakeProcess(FakeProcess.Recording("normal"))]);
        await using var c = new ClaudeCodeConversation(processes.Dequeue, interruptWait: TimeSpan.FromMilliseconds(50));
        await foreach (var _ in c.SendAsync(Question, Now))
        {
            break;
        }

        Assert.True(stuck.Disposed);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task A_process_that_died_between_questions_is_replaced()
    {
        var processes = new Queue<FakeProcess>([
            new FakeProcess(FakeProcess.Recording("normal")) { ExitsAtEnd = true },
            new FakeProcess(FakeProcess.Recording("normal")),
        ]);
        await using var c = new ClaudeCodeConversation(processes.Dequeue);
        await All(c.SendAsync(Question, Now));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task It_says_when_the_process_ended_and_the_questions_are_forgotten()
    {
        var processes = new Queue<FakeProcess>([
            new FakeProcess(FakeProcess.Turns("two-turns")) { ExitsAtEnd = true },
            new FakeProcess(FakeProcess.Recording("normal")),
        ]);
        await using var c = new ClaudeCodeConversation(processes.Dequeue);
        Assert.True(c.Remembers); // there is nothing to forget yet

        await All(c.SendAsync(Question, Now));
        Assert.True(c.Remembers);

        await All(c.SendAsync(Question, Now)); // and here the process ends
        for (var i = 0; i < 200 && c.Remembers; i++)
        {
            await Task.Delay(5, Now);
        }

        Assert.Equal(1, c.Starts);
        Assert.False(c.Remembers);

        await All(c.SendAsync(Question, Now));
        Assert.Equal(2, c.Starts);
        Assert.True(c.Remembers);
    }

    /// <summary>For example after an update that no longer knows one of our options.</summary>
    [Fact]
    public async Task A_program_that_ends_at_once_is_reported_with_its_own_words()
    {
        await using var c = new ClaudeCodeConversation(() => Program("echo unknown option --effort 1>&2 & exit 1"));
        c.WarmUp();
        await Task.Delay(300, Now);
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Large, Now)));
        Assert.Equal(AiFailure.Unknown, e.Failure);
        Assert.Contains("unknown option --effort", e.Message);
    }

    [Fact]
    public async Task A_program_that_was_removed_is_reported_and_works_again_when_it_is_back()
    {
        var isThere = false;
        await using var c = new ClaudeCodeConversation(() => isThere
            ? new FakeProcess(FakeProcess.Recording("normal"))
            : new JsonLineProcess(new(@"C:\not\there\claude.exe")));
        var e = await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(AiFailure.NotInstalled, e.Failure);
        isThere = true;
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    /// <summary>The picture is larger than what Windows holds for a program that is not reading yet.</summary>
    [Fact]
    public async Task Cancelling_works_while_the_question_is_still_being_handed_over()
    {
        var started = 0;
        await using var c = new ClaudeCodeConversation(() => started++ == 0
            ? Program("ping -n 20 127.0.0.1 >nul")
            : new FakeProcess(FakeProcess.Recording("normal")));
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var clock = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => All(c.SendAsync(Large, stop.Token)));
        Assert.InRange(clock.ElapsedMilliseconds, 0, 3000);
        Assert.Equal(1, started);
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    [Fact]
    public async Task After_signed_out_the_next_question_starts_afresh()
    {
        var processes = new Queue<FakeProcess>([
            new FakeProcess(FakeProcess.Recording("signed-out")),
            new FakeProcess(FakeProcess.Recording("normal")),
        ]);
        await using var c = new ClaudeCodeConversation(processes.Dequeue);
        await Assert.ThrowsAsync<AiException>(() => All(c.SendAsync(Question, Now)));
        Assert.Equal(RecordedAnswer("normal"), string.Concat(await All(c.SendAsync(Question, Now))));
    }

    /// <summary>As when the app closes, or another AI is chosen, in the middle of an answer.</summary>
    [Fact]
    public async Task Closing_during_an_answer_ends_it_with_a_reason()
    {
        var c = Conversation(new FakeProcess(UpToTextPiece(3)));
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

    private static readonly AiTurn Large = new("Where?", new(new byte[1_000_000], 10, 20));

    private static JsonLineProcess Program(string command) =>
        new(new(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", command]));

    private static ClaudeCodeConversation Conversation(FakeProcess process) => new(() => process);

    /// <summary>The answer as Claude Code repeats it whole at the end of the turn.</summary>
    private static string RecordedAnswer(string name) =>
        JsonDocument.Parse(FakeProcess.Turns(name)[0][^1]).RootElement.GetProperty("result").GetString()!;

    private static string[] UpToTextPiece(int count)
    {
        var lines = FakeProcess.Recording("normal");
        var last = lines.Index().Where(l => l.Item.Contains("\"text_delta\"")).ElementAt(count - 1).Index;
        return lines[..(last + 1)];
    }

    private static async Task<List<string>> All(IAsyncEnumerable<string> pieces)
    {
        var all = new List<string>();
        await foreach (var piece in pieces)
        {
            all.Add(piece);
        }

        return all;
    }
}
