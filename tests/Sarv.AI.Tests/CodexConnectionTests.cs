using Sarv.AI.Codex;
using Sarv.AI.Programs;
using Sarv.Core.Ai;

namespace Sarv.AI.Tests;

public sealed class CodexConnectionTests : IDisposable
{
    private static readonly ProgramStart Cmd = new(Path.Combine(Environment.SystemDirectory, "cmd.exe"), []);

    private readonly string _app = Directory.CreateTempSubdirectory("sarv-test").FullName;

    private static CancellationToken Now => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_app, recursive: true);

    [Fact]
    public async Task Missing_codex_is_reported_as_not_installed()
    {
        var connection = new CodexConnection(_app, () => null);
        var status = await connection.CheckAsync(Now);
        Assert.Equal((false, AiFailure.NotInstalled), (status.Ready, status.Problem));
        var e = await Assert.ThrowsAsync<AiException>(() => connection.StartAsync(new("x", "m"), Now));
        Assert.Equal(AiFailure.NotInstalled, e.Failure);
    }

    [Fact]
    public async Task Signed_in_is_ready_and_the_email_address_goes_nowhere()
    {
        var status = await Connection(new FakeCodex()).CheckAsync(Now);
        Assert.Equal((true, null, "0.180.0"), (status.Ready, status.Problem, status.Detail));
    }

    [Theory]
    [InlineData("""{"account":null,"requiresOpenaiAuth":true}""", AiFailure.SignedOut)]
    [InlineData("""{"other":1}""", AiFailure.Unknown)]
    public async Task Other_answers_are_not_ready(string account, AiFailure problem)
    {
        var codex = new FakeCodex { Account = account };
        var status = await Connection(codex).CheckAsync(Now);
        Assert.Equal((false, problem), (status.Ready, status.Problem));
        Assert.True(codex.Disposed);
    }

    [Fact]
    public async Task A_check_that_is_never_answered_is_given_up()
    {
        var connection = new CodexConnection(_app, () => Cmd, _ => new FakeCodex { Account = null }, TimeSpan.FromMilliseconds(100));
        Assert.Equal(AiFailure.Unknown, (await connection.CheckAsync(Now)).Problem);
    }

    [Fact]
    public async Task A_talk_runs_in_an_empty_folder_that_is_removed_afterwards()
    {
        string? folder = null;
        var connection = new CodexConnection(_app, () => Cmd, info =>
        {
            folder = info.WorkingDirectory;
            return new FakeCodex();
        });
        await using (await connection.StartAsync(new("Teach.", "m"), Now))
        {
            Assert.StartsWith(_app, folder);
            Assert.Empty(Directory.EnumerateFileSystemEntries(folder!));
        }

        Assert.False(Directory.Exists(folder));
        Assert.Empty(Directory.GetFiles(_app, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_talk_that_cannot_start_leaves_nothing_behind()
    {
        var connection = new CodexConnection(_app, () => new(Path.Combine(_app, "gone.exe"), []));
        var e = await Assert.ThrowsAsync<AiException>(() => connection.StartAsync(new("x", "m"), Now));
        Assert.Equal(AiFailure.NotInstalled, e.Failure);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_app, "codex")));
    }

    /// <summary>A key left in Windows' settings would be billed in place of the student's plan.</summary>
    [Fact]
    public void Stray_keys_are_not_passed_on_but_the_place_of_the_sign_in_is()
    {
        foreach (var name in new[] { "OPENAI_API_KEY", "OPENAI_BASE_URL", "CODEX_API_KEY", "CODEX_HOME" })
        {
            Environment.SetEnvironmentVariable(name, "stray");
        }

        var names = CodexConnection.Info(Cmd, _app).Environment.Keys;
        foreach (var name in new[] { "OPENAI_API_KEY", "OPENAI_BASE_URL", "CODEX_API_KEY", "CODEX_HOME" })
        {
            Environment.SetEnvironmentVariable(name, null);
        }

        Assert.Equal(["CODEX_HOME"], names.Where(n => n.StartsWith("OPENAI", StringComparison.Ordinal) || n.StartsWith("CODEX", StringComparison.Ordinal)));
    }

    [Fact]
    public void Hooks_and_plugins_are_off() =>
        Assert.Equal(
            ["app-server", "--disable", "hooks", "--disable", "plugins", "-c", "model_verbosity=\"low\""],
            CodexConnection.Info(Cmd, _app).ArgumentList);

    [Fact]
    public void The_normal_model_is_one_of_those_offered()
    {
        var offer = CodexConnection.Offer;
        Assert.Equal("codex", offer.ConnectionId);
        Assert.Contains(offer.Normal, offer.Models.Select(m => m.Id));
    }

    private CodexConnection Connection(FakeCodex codex) => new(_app, () => Cmd, _ => codex);
}
