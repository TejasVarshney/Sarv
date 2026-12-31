using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using Sarv.Core.Settings;

namespace Sarv.Shell.Logic;

/// <param name="Megabytes">For the student, who has to agree to the download.</param>
internal sealed record SpeechFile(string Name, int Megabytes, string Sha256);

/// <param name="Share">From 0 to 1.</param>
internal sealed record SpeechDownload(SpeechModel Model, double Share);

/// <summary>
/// The files that turn speech into text. They are too large to come with the app, so the student is asked, and then they
/// are downloaded once and checked. A download goes on while the student looks at other pages.
/// </summary>
internal sealed class SpeechFiles
{
    private const string Source = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/";
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(60);

    private readonly string _folder;
    private readonly string? _shared;
    private readonly HttpMessageHandler? _web;
    private readonly TimeSpan _patience;
    private readonly Func<SpeechModel, SpeechFile> _about;
    private readonly Lock _gate = new();
    private CancellationTokenSource? _stop;
    private Task _running = Task.CompletedTask;

    /// <param name="folder">The app's own folder for them.</param>
    /// <param name="shared">Another place to look, for people who work on Sarv.</param>
    public SpeechFiles(string folder, string? shared)
        : this(folder, shared, null, Silence, About)
    {
    }

    internal SpeechFiles(string folder, string? shared, HttpMessageHandler? web, TimeSpan patience, Func<SpeechModel, SpeechFile> about) =>
        (_folder, _shared, _web, _patience, _about) = (folder, shared, web, patience, about);

    /// <summary><see cref="Now"/> or <see cref="Problem"/> changed. Comes on any thread.</summary>
    public event Action? Changed;

    /// <summary>The download under way, or null.</summary>
    public SpeechDownload? Now { get; private set; }

    /// <summary>Why the last download failed, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>The same names and checksums as in tools/models.ps1. They are published beside the files.</summary>
    public static SpeechFile About(SpeechModel model) => model == SpeechModel.Fast
        ? new("ggml-small-q5_1.bin", 190, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb")
        : new("ggml-large-v3-turbo-q5_0.bin", 574, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2");

    /// <summary>Where the file is, or null when it is not on this PC.</summary>
    public string? Find(SpeechModel model) =>
        new[] { _folder, _shared }.OfType<string>().Select(f => Path.Combine(f, About(model).Name)).FirstOrDefault(File.Exists);

    /// <summary>The folder with the Kokoro voices, or null when they are not on this PC. For now, only tools/models.ps1 gets them.</summary>
    public string? FindVoices() => new[] { _folder, _shared }.OfType<string>().Select(f => Path.Combine(f, "kokoro-v1.0")).FirstOrDefault(Directory.Exists);

    /// <summary>Downloads it. Call it only when the student has agreed. Ends when that is over, and never throws.</summary>
    public Task GetAsync(SpeechModel model)
    {
        lock (_gate)
        {
            if (_stop is not null)
            {
                return Task.CompletedTask;
            }

            _stop = new();
            return _running = Task.Run(() => RunAsync(model, _stop.Token));
        }
    }

    public async Task StopAsync()
    {
        Task running;
        lock (_gate)
        {
            _stop?.Cancel();
            running = _running;
        }

        await running;
    }

    private async Task RunAsync(SpeechModel model, CancellationToken ct)
    {
        string? problem = null;
        try
        {
            Tell(new(model, 0), null);
            await DownloadAsync(model, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"A speech model could not be downloaded: {e}");
            problem = Texts.Get(e switch
            {
                InvalidDataException => Text.DownloadDamaged,
                UnauthorizedAccessException or IOException { HResult: unchecked((int)0x80070070) } => Text.DownloadNoRoom,
                _ => Text.DownloadStopped,
            });
        }

        lock (_gate)
        {
            _stop!.Dispose();
            _stop = null;
        }

        Tell(null, problem);
    }

    private async Task DownloadAsync(SpeechModel model, CancellationToken ct)
    {
        var file = _about(model);
        var final = Path.Combine(_folder, file.Name);
        var unfinished = final + ".part";
        Directory.CreateDirectory(_folder);
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var client = _web is null ? new HttpClient() : new HttpClient(_web, disposeHandler: false))
            using (var patience = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                // Large files take long; what must not happen is that nothing comes at all.
                client.Timeout = Timeout.InfiniteTimeSpan;
                patience.CancelAfter(_patience);
                using var answer = await client.GetAsync(Source + file.Name, HttpCompletionOption.ResponseHeadersRead, patience.Token);
                if (answer.StatusCode != HttpStatusCode.OK)
                {
                    throw new HttpRequestException($"The server answered {(int)answer.StatusCode}.");
                }

                var length = answer.Content.Headers.ContentLength ?? file.Megabytes * 1_000_000L;
                await using var from = await answer.Content.ReadAsStreamAsync(patience.Token);
                await using var to = File.Create(unfinished);
                var buffer = new byte[1 << 17];
                var (done, told) = (0L, 0);
                while (true)
                {
                    patience.CancelAfter(_patience);
                    var read = await from.ReadAsync(buffer, patience.Token);
                    if (read == 0)
                    {
                        break;
                    }

                    hash.AppendData(buffer, 0, read);
                    await to.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if ((int)(done * 100 / length) is var percent && percent > told)
                    {
                        told = percent;
                        Tell(new(model, Math.Min(1, (double)done / length)), null);
                    }
                }
            }

            if (Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256)
            {
                throw new InvalidDataException("The checksum is not the published one.");
            }

            File.Move(unfinished, final, overwrite: true);
        }
        finally
        {
            File.Delete(unfinished);
        }
    }

    private void Tell(SpeechDownload? now, string? problem)
    {
        (Now, Problem) = (now, problem);
        Changed?.Invoke();
    }
}
