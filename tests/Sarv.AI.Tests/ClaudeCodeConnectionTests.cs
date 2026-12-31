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
        var arguments = ClaudeCodeConnection.Arguments("claude-haiku-5-5", @"C:\app\instructions.txt");
        Assert.Equal("", arguments[arguments.IndexOf("--tools") + 1]);
        Assert.Equal("", arguments[arguments.IndexOf("--setting-sources") + 1]);
        Assert.Equal(@"C:\app\instructions.txt", arguments[arguments.IndexOf("--system-prompt-file") + 1]);
        Assert.Equal("claude-haiku-5-5", arguments[arguments.IndexOf("--model") + 1]);
        Assert.Contains("--strict-mcp-config", arguments);
        Assert.Contains("--no-session-persistence", arguments);
    }

    /// <summary>Windows refuses to start a program with more than about 32,000 characters after its name.</summary>
    [Fact]
    public async Task Long_instructions_are_given_in_a_file_that_is_removed_afterwards()
    {
        var app = Directory.CreateTempSubdirectory("sarv-test").FullName;
        var instructions = new string('क', 40_000);
        try
        {
            var connection = new ClaudeCodeConnection(app, () => Path.Combine(Environment.SystemDirectory, "cmd.exe"), NeverRun);
            await using (await connection.StartAsync(new(instructions, "m"), Now))
            {
                var file = Assert.Single(Directory.GetFiles(app, "*", SearchOption.AllDirectories));
                Assert.Equal(instructions, await File.ReadAllTextAsync(file, Now));
                Assert.Contains(Directory.GetDirectories(app, "*", SearchOption.AllDirectories), d => !Directory.EnumerateFileSystemEntries(d).Any());
            }

            Assert.Empty(Directory.GetFiles(app, "*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(app, recursive: true);
        }
    }

    [Fact]
    public async Task A_program_that_cannot_be_started_is_reported_and_leaves_nothing_behind()
    {
        var app = Directory.CreateTempSubdirectory("sarv-test").FullName;
        try
        {
            var connection = new ClaudeCodeConnection(app, () => Path.Combine(app, "gone.exe"), NeverRun);
            var e = await Assert.ThrowsAsync<AiException>(() => connection.StartAsync(new("x", "m"), Now));
            Assert.Equal(AiFailure.NotInstalled, e.Failure);
            Assert.Empty(Directory.GetDirectories(Path.Combine(app, "claude-code")));
        }
        finally
        {
            Directory.Delete(app, recursive: true);
        }
    }

    private static Task<(int Exit, string Output)> NeverRun(string file, IReadOnlyList<string> arguments, CancellationToken ct) =>
        throw new InvalidOperationException("Nothing should be run.");
}
