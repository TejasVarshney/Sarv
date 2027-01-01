using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sarv.Core.Boards;

namespace Sarv.Board.Pictures;

/// <summary>
/// Takes pictures from the articles of the English Wikipedia. It is told the title that is looked for, and nothing else
/// about the student. What it answers is foreign: nothing of it is used as a path, and only Wikimedia's own servers are
/// asked for the picture.
/// </summary>
public sealed partial class WikipediaPictures : IPictureFinder, IDisposable
{
    private const string Wikipedia = "https://en.wikipedia.org/w/api.php?format=json&formatversion=2&";

    /// <summary>Wikimedia wants to know which program asks, and blocks those that do not say.</summary>
    private const string Program = "teaching-app/1.0";

    private const int MostOfAnswer = 4 << 20;
    private const int MostOfPicture = 8 << 20;
    private const int Smallest = 300;
    private const int LongestCredit = 90;

    /// <summary>Enough for every author and description. Some have whole tables.</summary>
    private const int LongestText = 4000;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);

    private static readonly HashSet<string> NoDrawings = ["icon", "logo", "symbol", "flag", "shackle", "metro"];

    private static readonly HashSet<string> SmallWords =
    [
        "a", "an", "and", "are", "as", "at", "be", "by", "for", "from", "has", "have", "how", "in", "into", "is", "it", "its", "of", "on", "or", "that",
        "the", "their", "they", "this", "to", "was", "were", "what", "when", "where", "which", "with",
    ];

    private readonly HttpClient _web;
    private readonly TimeSpan _patience;

    // Wikimedia asks programs to do little at the same time.
    private readonly SemaphoreSlim _turns = new(2);

    /// <param name="handler">In place of the internet, for checks.</param>
    public WikipediaPictures(HttpMessageHandler? handler = null)
        : this(handler ?? Internet(), Patience)
    {
    }

    /// <param name="patience">For one picture in all.</param>
    internal WikipediaPictures(HttpMessageHandler handler, TimeSpan patience) =>
        (_web, _patience) = (new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan }, patience);

    [SuppressMessage("Design", "CA1031", Justification = "Whatever went wrong, the lesson goes on without the picture.")]
    public async Task<PictureData?> FindAsync(string search, string caption, CancellationToken ct)
    {
        try
        {
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
            patience.CancelAfter(_patience);
            return await FindNowAsync(search, caption, patience.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException && !ct.IsCancellationRequested)
        {
            Trace.TraceWarning($"No picture could be had from Wikipedia: {e}");
            return null;
        }
    }

    public void Dispose() => _web.Dispose();

    /// <summary>It follows nobody to another server, and keeps no cookies by which the student could be known again.</summary>
    internal static HttpMessageHandler Internet() =>
        new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All };

    private async Task<PictureData?> FindNowAsync(string search, string caption, CancellationToken ct)
    {
        // The sign stands between titles.
        var title = search.Replace('|', ' ').Trim();
        var (files, lead) = await ReadAsync(title, ct).ConfigureAwait(false);
        if (files.Count == 0 && await NearestAsync(title, ct).ConfigureAwait(false) is { } nearest && nearest != title)
        {
            (files, lead) = await ReadAsync(nearest, ct).ConfigureAwait(false);
        }

        if (Best([.. files.Select(f => Usable(f, lead)).OfType<Candidate>()], Words($"{search} {caption}")) is not { } best)
        {
            return null;
        }

        var (png, width, height) = ForeignPicture.Read(await GetAsync(best.Picture, MostOfPicture, ct).ConfigureAwait(false));
        return new(png, width, height, best.Credit, best.Page);
    }

    /// <summary>
    /// The one that has most of these words, by the usual measure of search engines (BM25, with its usual numbers). Only
    /// counting them goes wrong: a word that nearly every file of the article has says little, and a description of many
    /// sentences has some of them by chance.
    /// </summary>
    /// <returns>Null when none has any of them. A picture of something else is worse than none.</returns>
    private static Candidate? Best(IReadOnlyList<Candidate> all, HashSet<string> wanted)
    {
        const double enough = 1.2, forLength = 0.75;

        // People chose it to show what the article is about. Half or twice as much chose the same in ten real articles.
        const double forLead = 1;
        if (all.Count == 0)
        {
            return null;
        }

        var usualLength = all.Average(c => c.Length);
        var rarity = wanted.ToDictionary(w => w, w =>
        {
            var with = all.Count(c => c.Has(w) > 0);
            return Math.Log(1 + ((all.Count - with + 0.5) / (with + 0.5)));
        });
        var (best, fits) = all.Select(c => (Candidate: c, Fits: Fits(c))).MaxBy(c => c.Fits);
        return fits > 0 ? best : null;

        double Fits(Candidate c)
        {
            var slowly = enough * (1 - forLength + (forLength * c.Length / usualLength));
            return (c.IsLead ? forLead : 0) + wanted.Sum(w => rarity[w] * c.Has(w) * (enough + 1) / (c.Has(w) + slowly));
        }
    }

    /// <summary>What is known of the files in an article, and which one stands at its top. None when there is no such article.</summary>
    private async Task<(IReadOnlyList<JsonElement> Files, string? Lead)> ReadAsync(string title, CancellationToken ct)
    {
        // The files come by their names and not as they stand in the article, so the first one has to be asked for.
        var article = $"action=query&redirects=1&titles={Uri.EscapeDataString(title)}";
        var answers = await Task.WhenAll(AskAsync(
            $"{article}&generator=images&gimlimit=40&prop=imageinfo&iiprop=url%7Csize%7Cmime%7Cextmetadata"
            + "&iiurlwidth=900&iiextmetadatalanguage=en&iiextmetadatafilter=LicenseShortName%7CArtist%7CImageDescription%7CNonFree", ct), AskAsync($"{article}&prop=pageimages&piprop=name", ct)).ConfigureAwait(false);
        return (Pages(answers[0]), Pages(answers[1]).Select(p => TextAt(p, "pageimage")).FirstOrDefault()?.Replace('_', ' '));
    }

    private static IReadOnlyList<JsonElement> Pages(JsonElement answer) =>
        At(answer, "query", "pages") is { ValueKind: JsonValueKind.Array } pages ? [.. pages.EnumerateArray()] : [];

    private async Task<string?> NearestAsync(string title, CancellationToken ct)
    {
        // What was typed, then the titles, and then their descriptions and addresses.
        var answer = await AskAsync($"action=opensearch&limit=1&namespace=0&search={Uri.EscapeDataString(title)}", ct).ConfigureAwait(false);
        return answer.ValueKind == JsonValueKind.Array && answer.GetArrayLength() > 1 && answer[1] is { ValueKind: JsonValueKind.Array } titles && titles.GetArrayLength() > 0
            && titles[0].ValueKind == JsonValueKind.String
            ? titles[0].GetString()
            : null;
    }

    private async Task<JsonElement> AskAsync(string question, CancellationToken ct)
    {
        var answer = JsonSerializer.Deserialize<JsonElement>(await GetAsync(new(Wikipedia + question), MostOfAnswer, ct).ConfigureAwait(false));

        // Being too busy comes with a good status. Then nothing more may be asked.
        return At(answer, "error") is null ? answer : throw new InvalidDataException("Wikipedia refused the question.");
    }

    /// <exception cref="Exception">There is no answer, it is not a good one, or it is too large.</exception>
    private async Task<byte[]> GetAsync(Uri address, int most, CancellationToken ct)
    {
        await _turns.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await GetNowAsync(address, most, ct).ConfigureAwait(false);
        }
        finally
        {
            _turns.Release();
        }
    }

    private async Task<byte[]> GetNowAsync(Uri address, int most, CancellationToken ct)
    {
        using var asking = new HttpRequestMessage(HttpMethod.Get, address);
        asking.Headers.TryAddWithoutValidation("User-Agent", Program);
        using var answer = await _web.SendAsync(asking, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        if (answer.Content.Headers.ContentLength > most)
        {
            throw new InvalidDataException("The answer is too large.");
        }

        // The length can be missing or wrong, and grows when it is unpacked.
        await using var from = await answer.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var whole = new MemoryStream();
        var piece = new byte[1 << 16];
        while (await from.ReadAsync(piece, ct).ConfigureAwait(false) is > 0 and var read)
        {
            if (whole.Length + read > most)
            {
                throw new InvalidDataException("The answer is too large.");
            }

            whole.Write(piece, 0, read);
        }

        return whole.ToArray();
    }

    /// <summary>Null for a file that cannot be shown, or that would not help anybody.</summary>
    /// <param name="lead">The name of the file at the top of the article.</param>
    private static Candidate? Usable(JsonElement file, string? lead)
    {
        if (TextAt(file, "title")?.Split(':', 2)[^1] is not { } title || At(file, "imageinfo") is not { ValueKind: JsonValueKind.Array } all || all.GetArrayLength() == 0)
        {
            return null;
        }

        var (info, name) = (all[0], Words(title.LastIndexOf('.') is > 0 and var ending ? title[..ending] : title));
        var isGood = TextAt(info, "mime") switch
        {
            "image/jpeg" or "image/png" => NumberAt(info, "width") >= Smallest && NumberAt(info, "height") >= Smallest,

            // The size of a drawing made of lines says nothing, but its name does.
            "image/svg+xml" => !name.Overlaps(NoDrawings),
            _ => false,
        };
        string? More(string key) => TextAt(info, "extmetadata", key, "value");
        if (!isGood || PlainText(More("LicenseShortName")) is not { Length: > 0 } licence || More("NonFree") is not null
            || AddressOf(TextAt(info, "thumburl"), "wikimedia.org") is not { } picture)
        {
            return null;
        }

        var page = AddressOf(TextAt(info, "descriptionurl"), "wikimedia.org", "wikipedia.org");
        var from = page?.Host == "en.wikipedia.org" ? "Wikipedia" : "Wikimedia Commons";
        return new(
            picture, page?.AbsoluteUri, Credit(PlainText(More("Artist")), $"{Cut(licence, 40)}, {from}"), name, Words(PlainText(More("ImageDescription"))),
            title == lead);
    }

    /// <summary>An address at one of these names or below it, and nowhere else.</summary>
    private static Uri? AddressOf(string? text, params string[] owners) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address) && address is { Scheme: "https", IsDefaultPort: true, UserInfo: "" }
        && owners.Any(o => address.Host == o || address.Host.EndsWith($".{o}", StringComparison.Ordinal))
            ? address
            : null;

    private static string Credit(string author, string rest) => author.Length == 0 ? rest : $"{Cut(author, LongestCredit - rest.Length - 2)}, {rest}";

    private static string Cut(string text, int most)
    {
        if (text.Length <= most)
        {
            return text;
        }

        // Not inside a word, and never inside a letter that takes two places.
        var end = text.LastIndexOf(' ', most - 1);
        end = end > most / 2 ? end : char.IsLowSurrogate(text[most - 1]) ? most - 2 : most - 1;
        return text[..end].TrimEnd(' ', ',', ';') + "…";
    }

    /// <summary>What a person would read of a piece of a web page.</summary>
    private static string PlainText(string? html)
    {
        var text = html is { Length: > LongestText } ? html[..LongestText] : html ?? "";
        text = Mark().Replace(SmallMark().Replace(Hidden().Replace(text, ""), ""), " ");
        return Blank().Replace(WebUtility.HtmlDecode(text), " ").Trim();
    }

    private static HashSet<string> Words(string text)
    {
        // One leaf or many leaves are seldom told apart in the name of a file.
        static string One(string word) => word.Length > 3 && word[^1] == 's' && word[^2] != 's' ? word[..^1] : word;
        return [.. Word().Matches(text.ToLowerInvariant()).Select(w => w.Value).Where(w => !SmallWords.Contains(w)).Select(One)];
    }

    private static JsonElement? At(JsonElement from, params string[] path)
    {
        foreach (var name in path)
        {
            if (from.ValueKind != JsonValueKind.Object || !from.TryGetProperty(name, out from))
            {
                return null;
            }
        }

        return from;
    }

    private static string? TextAt(JsonElement from, params string[] path) => At(from, path) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    private static double NumberAt(JsonElement from, string name) =>
        At(from, name) is { ValueKind: JsonValueKind.Number } number && number.TryGetDouble(out var value) ? value : 0;

    /// <summary>Names are often there a second time, for programs.</summary>
    [GeneratedRegex("""<(\w+)[^>]*display:\s*none[^>]*>.*?</\1>""", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Hidden();

    /// <summary>Marks that can stand in the middle of a word.</summary>
    [GeneratedRegex("</?(a|abbr|b|bdi|em|i|small|span|strong|sub|sup|u)\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex SmallMark();

    [GeneratedRegex("<[^>]*(>|$)")]
    private static partial Regex Mark();

    /// <summary>Also what turns the direction of writing, and would reach beyond the credit.</summary>
    [GeneratedRegex(@"[\s\p{Cc}\u200E\u200F\u202A-\u202E\u2066-\u2069]+")]
    private static partial Regex Blank();

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+")]
    private static partial Regex Word();

    /// <param name="Page">The address of the page about it.</param>
    /// <param name="IsLead">It stands at the top of the article.</param>
    private sealed record Candidate(Uri Picture, string? Page, string Credit, HashSet<string> Name, HashSet<string> About, bool IsLead)
    {
        /// <summary>What a picture is called says more than what else is told of it.</summary>
        private const int ForName = 2;

        public int Length { get; } = Math.Max(1, (ForName * Name.Count) + About.Count);

        public int Has(string word) => (Name.Contains(word) ? ForName : 0) + (About.Contains(word) ? 1 : 0);
    }
}
