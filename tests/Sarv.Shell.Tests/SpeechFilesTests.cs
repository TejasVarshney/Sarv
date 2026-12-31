using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Sarv.Core.Settings;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

/// <summary>Nothing here goes to the internet: the answers are made up.</summary>
public sealed partial class SpeechFilesTests : IDisposable
{
    private static readonly byte[] Model = [.. Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7))];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Sarv.Shell.Tests", Guid.NewGuid().ToString("N"));
    private readonly Server _server = new();

    public SpeechFilesTests() => ResourceFile.Use();

    private string Mine => Path.Combine(_folder, "private", "speech");

    private string Shared => Path.Combine(_folder, "shared");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void The_apps_own_file_comes_first_then_the_shared_one()
    {
        var files = Files();
        Assert.Null(files.Find(SpeechModel.Fast));
        Directory.CreateDirectory(Shared);
        File.WriteAllText(Path.Combine(Shared, "ggml-small-q5_1.bin"), "");
        Assert.Equal(Path.Combine(Shared, "ggml-small-q5_1.bin"), files.Find(SpeechModel.Fast));
        Directory.CreateDirectory(Mine);
        File.WriteAllText(Path.Combine(Mine, "ggml-small-q5_1.bin"), "");
        Assert.Equal(Path.Combine(Mine, "ggml-small-q5_1.bin"), files.Find(SpeechModel.Fast));
        Assert.Null(files.Find(SpeechModel.Exact));
    }

    [Fact]
    public async Task A_download_is_checked_and_then_there()
    {
        var files = Files();
        var shares = new List<double>();
        files.Changed += () =>
        {
            if (files.Now is { } now)
            {
                shares.Add(now.Share);
            }
        };
        await files.GetAsync(SpeechModel.Fast);
        Assert.Null(files.Problem);
        Assert.Null(files.Now);
        Assert.Equal(Model, File.ReadAllBytes(files.Find(SpeechModel.Fast)!));
        Assert.Equal(["https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin"], _server.Asked);
        Assert.Equal(shares.Order(), shares);
        Assert.Single(Directory.GetFiles(Mine));
    }

    [Fact]
    public async Task A_file_with_another_checksum_is_thrown_away()
    {
        _server.Answer = [.. Model.Reverse()];
        await Fails("The download was damaged. Try again.");
    }

    [Fact]
    public async Task A_download_that_breaks_off_leaves_nothing()
    {
        _server.BreaksAfter = 100_000;
        await Fails("The download stopped. Check the internet connection and try again.");
    }

    [Fact]
    public async Task A_server_that_says_no_leaves_nothing()
    {
        _server.Status = HttpStatusCode.NotFound;
        await Fails("The download stopped. Check the internet connection and try again.");
    }

    [Fact]
    public async Task A_server_that_falls_silent_does_not_keep_it_waiting_for_ever()
    {
        _server.HangsAfter = 100_000;
        await Fails("The download stopped. Check the internet connection and try again.", TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task Stopping_it_leaves_nothing_and_is_no_problem()
    {
        _server.HangsAfter = 100_000;
        var files = Files();
        var getting = files.GetAsync(SpeechModel.Fast);
        await _server.Hangs.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await files.StopAsync();
        await getting;
        Assert.Null(files.Problem);
        Assert.Null(files.Now);
        Assert.Empty(Directory.GetFiles(Mine));
    }

    [Fact]
    public async Task A_second_wish_while_one_is_under_way_changes_nothing()
    {
        _server.HangsAfter = 100_000;
        var files = Files();
        var first = files.GetAsync(SpeechModel.Fast);
        await _server.Hangs.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await files.GetAsync(SpeechModel.Exact);
        Assert.Single(_server.Asked);
        await files.StopAsync();
        await first;
    }

    /// <summary>The developers' script gets the same files.</summary>
    [Fact]
    public void Names_and_checksums_are_those_of_the_script()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "Sarv.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        var script = File.ReadAllText(Path.Combine(folder, "tools", "models.ps1"));
        Assert.Equal(
            Listed().Matches(script).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).Order(),
            Enum.GetValues<SpeechModel>().Select(m => (SpeechFiles.About(m).Name, SpeechFiles.About(m).Sha256)).Order());
    }

    [GeneratedRegex(@"'(ggml-[\w.-]+)'\s*=\s*'([0-9a-f]{64})'")]
    private static partial Regex Listed();

    private SpeechFiles Files(TimeSpan? patience = null) => new(Mine, Shared, _server, patience ?? TimeSpan.FromSeconds(30),
        model => SpeechFiles.About(model) with { Sha256 = Convert.ToHexStringLower(SHA256.HashData(Model)) });

    private async Task Fails(string problem, TimeSpan? patience = null)
    {
        var files = Files(patience);
        await files.GetAsync(SpeechModel.Fast);
        Assert.Equal(problem, files.Problem);
        Assert.Null(files.Find(SpeechModel.Fast));
        Assert.Empty(Directory.GetFiles(Mine));
    }

    private sealed class Server : HttpMessageHandler
    {
        private readonly TaskCompletionSource _hangs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public byte[] Answer { get; set; } = Model;

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public int? BreaksAfter { get; set; }

        public int? HangsAfter { get; set; }

        public Task Hangs => _hangs.Task;

        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!.ToString());
            var content = new StreamContent(new Body(this));
            content.Headers.ContentLength = Answer.Length;
            return Task.FromResult(new HttpResponseMessage(Status) { Content = content });
        }

        private sealed class Body(Server server) : MemoryStream(server.Answer)
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
            {
                if (Position >= server.BreaksAfter)
                {
                    throw new IOException("The connection was closed.");
                }

                if (Position >= server.HangsAfter)
                {
                    server._hangs.TrySetResult();
                    await Task.Delay(Timeout.Infinite, ct);
                }

                return await base.ReadAsync(buffer[..Math.Min(buffer.Length, 50_000)], ct);
            }
        }
    }
}
