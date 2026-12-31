using System.Diagnostics;
using Sarv.AI.ClaudeCode;
using Sarv.AI.Programs;
using Sarv.Core.Ai;

namespace Sarv.AI.Tests;

[Collection("Windows' settings")]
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
        var connection = new ClaudeCodeConnection(Path.GetTempPath(), () => new("claude.exe", []), (_, arguments, _) =>
            Task.FromResult(arguments[0] == "--version" ? (0, "2.1.358 (Claude Code)") : (exit, output)));
        var status = await connection.CheckAsync(Now);
        Assert.Equal((ready, problem), (status.Ready, status.Problem));
        Assert.Contains(ready ? "2.1.358" : "", status.Detail);
    }

    [Fact]
    public async Task A_program_that_cannot_be_asked_is_a_problem_and_not_a_crash()
    {
        var connection = new ClaudeCodeConnection(Path.GetTempPath(), () => new(@"C:\not\there\claude.exe", []));
        var status = await connection.CheckAsync(Now);
        Assert.Equal((false, AiFailure.NotInstalled), (status.Ready, status.Problem));
    }

    [Fact]
    public async Task A_program_that_never_answers_is_given_up()
    {
        var clock = Stopwatch.StartNew();
        var sleeping = new ProgramStart(Cmd, ["/d", "/c", "ping -n 20 127.0.0.1 >nul & rem"]);
        await Assert.ThrowsAsync<TimeoutException>(() => sleeping.AskAsync([], _ => false, TimeSpan.FromMilliseconds(300), Now));
        Assert.InRange(clock.ElapsedMilliseconds, 0, 5000);

        var connection = new ClaudeCodeConnection(Path.GetTempPath(), () => sleeping, (_, _, _) => throw new TimeoutException());
        Assert.Equal(AiFailure.Unknown, (await connection.CheckAsync(Now)).Problem);
    }

    [Fact]
    public void The_students_own_settings_are_left_out()
    {
        Assert.Equal(
            [
                "-p", "--model", "claude-sonnet-5-6", "--effort", "low",
                "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--include-partial-messages",
                "--system-prompt-file", "i.txt",
                "--tools", "", "--setting-sources", "", "--strict-mcp-config", "--disable-slash-commands", "--no-session-persistence",
            ],
            ClaudeCodeConnection.Arguments("claude-sonnet-5-6", "i.txt"));
    }

    /// <summary>A key left in Windows' settings would be billed in place of the student's plan.</summary>
    [Fact]
    public async Task The_environment_has_no_CLAUDE_or_ANTHROPIC_names()
    {
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "stray");
        Environment.SetEnvironmentVariable("Claude_Code_Test", "stray");
        Environment.SetEnvironmentVariable("SARV_TEST", "kept");
        var shows = new ProgramStart(Cmd, ["/d", "/c", "set"]);

        var asked = await ClaudeCodeConnection.RunAsync(shows, [], Now);
        await using var process = new JsonLineProcess(ClaudeCodeConnection.Info(shows, [], Path.GetTempPath()));
        var talked = new List<string>();
        await foreach (var line in process.ReadAsync(Now))
        {
            talked.Add(line);
        }

        foreach (var names in new[] { asked.Output.Split('\n'), [.. talked] })
        {
            Assert.Contains(names, n => n.StartsWith("SARV_TEST=kept", StringComparison.Ordinal));
            Assert.DoesNotContain(names, n => n.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(names, n => n.StartsWith("ANTHROPIC", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Sonnet_is_the_normal_model()
    {
        var offer = ClaudeCodeConnection.Offer;
        Assert.Equal(("claude-code", "claude-sonnet-5-6"), (offer.ConnectionId, offer.Normal));
        Assert.Equal(["claude-sonnet-5-6", "claude-haiku-5-5", "claude-opus-5-6"], offer.Models.Select(m => m.Id));
        Assert.Contains("faster, less exact", offer.Models[1].Name);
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
            var connection = new ClaudeCodeConnection(app, () => new(Cmd, []), NeverRun);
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

    /// <summary>Claude Code tells the AI the path of the folder it runs in. A folder of the student's has their Windows name in its path.</summary>
    [Fact]
    public async Task It_runs_in_a_folder_whose_path_does_not_name_the_student()
    {
        var app = Directory.CreateTempSubdirectory("sarv-test").FullName;
        var told = Path.Combine(app, "where.txt");
        var agent = Path.Combine(app, "agent.cmd");
        await File.WriteAllTextAsync(agent, "@cd > \"%~dp0where.tmp\"\r\n@ren \"%~dp0where.tmp\" where.txt\r\n", Now);
        try
        {
            var connection = new ClaudeCodeConnection(app, () => new(agent, []), NeverRun);
            await using (await connection.StartAsync(new("x", "m"), Now))
            {
                for (var i = 0; i < 100 && !File.Exists(told); i++)
                {
                    await Task.Delay(50, Now);
                }
            }

            var where = (await File.ReadAllTextAsync(told, Now)).Trim();
            Assert.True(Directory.Exists(where), where);
            Assert.False(where.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase), where);
            Assert.False(where.StartsWith(app, StringComparison.OrdinalIgnoreCase), where);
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
            var connection = new ClaudeCodeConnection(app, () => new(Path.Combine(app, "gone.exe"), []), NeverRun);
            var e = await Assert.ThrowsAsync<AiException>(() => connection.StartAsync(new("x", "m"), Now));
            Assert.Equal(AiFailure.NotInstalled, e.Failure);
            Assert.Empty(Directory.GetDirectories(Path.Combine(app, "claude-code")));
        }
        finally
        {
            Directory.Delete(app, recursive: true);
        }
    }

    private static string Cmd => Path.Combine(Environment.SystemDirectory, "cmd.exe");

    private static Task<(int Exit, string Output)> NeverRun(ProgramStart program, IReadOnlyList<string> arguments, CancellationToken ct) =>
        throw new InvalidOperationException("Nothing should be run.");
}
