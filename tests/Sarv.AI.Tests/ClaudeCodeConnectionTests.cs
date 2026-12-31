using Sarv.AI.ClaudeCode;
using Sarv.Core.Ai;

namespace Sarv.AI.Tests;

public class ClaudeCodeConnectionTests
{
    private static CancellationToken Now => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missing_claude_is_reported_as_not_installed()
    {
        var status = await new ClaudeCodeConnection(Path.GetTempPath(), () => null, NeverRun).CheckAsync(Now);
        Assert.Equal((false, AiFailure.NotInstalled), (status.Ready, status.Problem));
    }

    [Fact]
    public async Task Starting_without_claude_says_it_is_not_installed()
    {
        var connection = new ClaudeCodeConnection(Path.GetTempPath(), () => null, NeverRun);
        var e = await Assert.ThrowsAsync<AiException>(() => connection.StartAsync(new("x", "m"), Now));
        Assert.Equal(AiFailure.NotInstalled, e.Failure);
    }

    [Theory]
    [InlineData(0, "{\"loggedIn\":true}", true, null)]
    [InlineData(1, "{\"loggedIn\":false}", false, AiFailure.SignedOut)]
    [InlineData(0, "something else", false, AiFailure.Unknown)]
    public async Task Sign_in_is_checked(int exit, string output, bool ready, AiFailure? problem)
    {
        var connection = new ClaudeCodeConnection(Path.GetTempPath(), () => "claude.exe", (_, arguments, _) =>
            Task.FromResult(arguments[0] == "--version" ? (0, "2.1.358 (Claude Code)") : (exit, output)));
        var status = await connection.CheckAsync(Now);
        Assert.Equal((ready, problem), (status.Ready, status.Problem));
        Assert.Contains(ready ? "2.1.358" : "", status.Detail);
    }

    [Fact]
    public void Tools_are_off_and_nothing_is_kept()
    {
        var arguments = ClaudeCodeConnection.Arguments(new("Teach.", "claude-haiku-5-5"));
        Assert.Equal("", arguments[arguments.IndexOf("--tools") + 1]);
        Assert.Equal("", arguments[arguments.IndexOf("--setting-sources") + 1]);
        Assert.Equal("Teach.", arguments[arguments.IndexOf("--system-prompt") + 1]);
        Assert.Equal("claude-haiku-5-5", arguments[arguments.IndexOf("--model") + 1]);
        Assert.Contains("--strict-mcp-config", arguments);
        Assert.Contains("--no-session-persistence", arguments);
    }

    private static Task<(int Exit, string Output)> NeverRun(string file, IReadOnlyList<string> arguments, CancellationToken ct) =>
        throw new InvalidOperationException("Nothing should be run.");
}
