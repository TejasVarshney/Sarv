using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Sarv.Board.Pictures;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;

namespace Sarv.Proof.Boards;

/// <summary>
/// Looks for the pictures of ten real topics, and draws them as the board does for a person to judge. What Wikipedia
/// answers is kept, so that another choice can be tried without asking again.
/// </summary>
internal static class FoundPicturesProof
{
    private const double MostSeconds = 3;
    private static readonly SizeD Page = new(1904, 1040);

    /// <summary>Captions as the AI writes them. They were not changed after seeing what was found.</summary>
    private static readonly Picture[] Topics =
    [
        new("Mitochondrion", "Inside a mitochondrion: ATP is made on the folded inner membrane"),
        new("Krebs cycle", "The Krebs cycle: acetyl-CoA goes in, CO₂ and NADH come out"),
        new("French Revolution", "The storming of the Bastille, 14 July 1789"),
        new("Transistor", "The first transistor, built at Bell Labs in 1947"),
        new("Taj Mahal", "The Taj Mahal in Agra, finished in 1653"),
        new("Water cycle", "How water moves between sea, air and land"),
        new("Supply and demand", "Where supply and demand meet, the price settles"),
        new("Black hole", "The first image of a black hole, in the galaxy M87"),
        new("DNA replication", "The replication fork: helicase opens the two strands"),
        new("Pythagorean theorem", "The squares on the two short sides fill the large one"),
    ];

    /// <param name="again">Whether the answers of the last run are taken instead of asking.</param>
    public static async Task<int> RunAsync(bool again)
    {
        var report = new Report();
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "pictures", "found"));
        var web = new Recorder(Path.Combine(folder, "answers"), again);
        using var pictures = new WikipediaPictures(web);
        var blocks = new List<BoardBlock>();
        foreach (var topic in Topics)
        {
            web.Log.Clear();
            var clock = Stopwatch.StartNew();
            var found = await pictures.FindAsync(topic.Search, topic.Caption, default);
            var seconds = clock.Elapsed.TotalSeconds;
            report.Check(topic.Search, found is not null && seconds <= MostSeconds,
                $"{seconds:F1} s, {(found is null ? "nothing" : $"{found.Width}x{found.Height}, {found.Png.Length / 1024} KB, \"{found.Credit}\", {found.Source}")} ({string.Join("; ", web.Log)})");
            blocks.Add(new($"b{blocks.Count + 1}", default, Writer.Teacher, found is null ? new BoardText(BoardTextKind.Note, topic.Caption) : topic) { Picture = found });
        }

        var sheet = Path.Combine(folder, "sheet.png");
        var pages = 1;
        PictureFile.Save(sheet, 16, 16, context => pages = BlocksProof.Draw(context, blocks, Chalk.Dark, Page));
        PictureFile.Save(sheet, (int)Page.Width, (int)Page.Height * pages, context => BlocksProof.Draw(context, blocks, Chalk.Dark, Page, pages));
        Report.Info("sheet", $"{sheet}: look whether 8 of 10 fit their caption");
        return report.ExitCode;
    }

    /// <summary>Asks as the app does, and keeps every good answer in a file whose name is made of nothing but the address.</summary>
    private sealed class Recorder : DelegatingHandler
    {
        private readonly string _folder;
        private readonly bool _again;

        public Recorder(string folder, bool again)
            : base(WikipediaPictures.Internet())
        {
            (_folder, _again) = (folder, again);
            Directory.CreateDirectory(folder);
        }

        public List<string> Log { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = request.RequestUri!.AbsoluteUri;
            var file = Path.Combine(_folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address)))[..16]);
            if (_again)
            {
                Log.Add(File.Exists(file) ? "kept" : $"not kept: {address}");
                return File.Exists(file)
                    ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(await File.ReadAllBytesAsync(file, cancellationToken)) }
                    : new(HttpStatusCode.NotFound);
            }

            var clock = Stopwatch.StartNew();
            var answer = await base.SendAsync(request, cancellationToken);
            await answer.Content.LoadIntoBufferAsync(16 << 20, cancellationToken);
            var bytes = await answer.Content.ReadAsByteArrayAsync(cancellationToken);
            Log.Add($"{(int)answer.StatusCode} {bytes.Length / 1024} KB {clock.ElapsedMilliseconds} ms");
            if (answer.IsSuccessStatusCode)
            {
                await File.WriteAllBytesAsync(file, bytes, cancellationToken);
            }

            return answer;
        }
    }
}
