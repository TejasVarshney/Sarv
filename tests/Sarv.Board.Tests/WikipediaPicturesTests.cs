using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sarv.Board.Pictures;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Windows;
using Vortice.WIC;

namespace Sarv.Board.Tests;

public sealed class WikipediaPicturesTests : IDisposable
{
    private const string Upload = "https://upload.wikimedia.org/";
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    private readonly StandInWeb _web = new();
    private readonly WikipediaPictures _pictures;

    public WikipediaPicturesTests() => _pictures = new(_web, Long);

    [Fact]
    public async Task Picks_the_picture_the_caption_names()
    {
        _web.Article = Stored("photosynthesis");
        Assert.NotNull(await Find("Photosynthesis", "The light reactions in the thylakoid membrane"));
        Assert.EndsWith("/960px-Thylakoid_membrane_3.svg.png", _web.Asked[^1].AbsolutePath);
        Assert.NotNull(await Find("Photosynthesis", "A simple overview of photosynthesis"));
        Assert.EndsWith("/960px-Simple_photosynthesis_overview.svg.png", _web.Asked[^1].AbsolutePath);
    }

    /// <summary>What Wikipedia answered on 2027-01-01. The first of its files with most of the words is a chart of suppliers.</summary>
    [Theory]
    [InlineData("Where supply and demand meet, the price settles", "Supply-demand-equilibrium.svg")]
    [InlineData("More demand: the curve makes a shift to the right", "Supply-demand-right-shift-demand.svg")]
    public async Task Picks_from_a_real_answer(string caption, string name)
    {
        _web.Article = Stored("supply-and-demand");
        _web.Lead = "Supply-demand-equilibrium.svg";
        Assert.Equal($"https://commons.wikimedia.org/wiki/File:{name}", (await Find("Supply and demand", caption))!.Source);
    }

    [Fact]
    public async Task Asks_by_the_title_and_tells_nothing_else()
    {
        _web.Article = Answer(Image("Secret.jpg"));
        await Find("Tom & Jerry|Secret", "A caption that stays here");
        Assert.Equal(["en.wikipedia.org", "en.wikipedia.org", "upload.wikimedia.org"], _web.Asked.Select(a => a.Host));
        Assert.All(_web.Asked.Take(2), a => Assert.Contains("redirects=1&titles=Tom%20%26%20Jerry%20Secret&", a.AbsoluteUri));
        Assert.DoesNotContain("stays", string.Concat(_web.Asked), StringComparison.Ordinal);
        Assert.All(_web.Headers, h => Assert.Equal("User-Agent: teaching-app/1.0", h));
    }

    [Theory]
    [InlineData("Tiny leaf.png", "image/png", 30, 30)]
    [InlineData("Low leaf.jpg", "image/jpeg", 800, 299)]
    [InlineData("Narrow leaf.jpg", "image/jpeg", 299, 800)]
    [InlineData("Leaf icon.svg", "image/svg+xml", 512, 512)]
    [InlineData("Leaf-Logo-v2.svg", "image/svg+xml", 512, 512)]
    [InlineData("Symbol leaf.svg", "image/svg+xml", 512, 512)]
    [InlineData("Flag of the leaf.svg", "image/svg+xml", 512, 512)]
    [InlineData("Leaf-protection-shackle.svg", "image/svg+xml", 512, 512)]
    [InlineData("Metabolic metro leaf.svg", "image/svg+xml", 512, 512)]
    [InlineData("Leaf.gif", "image/gif", 800, 600)]
    [InlineData("Leaf.webm", "video/webm", 800, 600)]
    [InlineData("Leaf.tif", "image/tiff", 800, 600)]
    public async Task Icons_and_small_pictures_are_left_out(string name, string mime, int width, int height)
    {
        _web.Article = Answer(Image(name, mime, width, height));
        Assert.Null(await Find("Leaf", "A leaf"));
        Assert.DoesNotContain(_web.Asked, a => a.Host != "en.wikipedia.org");
    }

    /// <summary>The size of a drawing made of lines says little, and a word inside another is not meant.</summary>
    [Theory]
    [InlineData("Silicon leaf.svg", "image/svg+xml", 24, 24)]
    [InlineData("Flagellum leaf.svg", "image/svg+xml", 24, 24)]
    [InlineData("Leaf icon.jpg", "image/jpeg", 800, 600)]
    [InlineData("Leaf.jpg", "image/jpeg", 300, 300)]
    public async Task Others_are_taken(string name, string mime, int width, int height)
    {
        _web.Article = Answer(Image(name, mime, width, height));
        Assert.NotNull(await Find("Leaf", "A leaf"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Fair use", true)]
    public async Task Without_a_free_licence_it_is_left_out(string? licence, bool isNonFree)
    {
        var image = Image("Leaf.jpg", licence: licence);
        if (isNonFree)
        {
            image["imageinfo"]![0]!["extmetadata"]!["NonFree"] = new JsonObject { ["value"] = "true" };
        }

        _web.Article = Answer(image);
        Assert.Null(await Find("Leaf", "A leaf"));
    }

    /// <summary>It was chosen by people to show what the article is about.</summary>
    [Fact]
    public async Task Of_two_that_fit_alike_the_one_at_the_top_of_the_article_wins()
    {
        _web.Article = Answer(Image("Root.jpg"), Image("Leaf one.jpg"), Image("Leaf two.jpg"));
        await Find("Leaf", "The leaves");
        Assert.EndsWith("Leaf_one.jpg", _web.Asked[^1].AbsolutePath);
        _web.Lead = "Leaf_two.jpg";
        await Find("Leaf", "The leaves");
        Assert.EndsWith("Leaf_two.jpg", _web.Asked[^1].AbsolutePath);

        // But not before one that the caption names.
        _web.Article = Answer(Image("Root.jpg"), Image("Leaf stomata.jpg"), Image("Leaf two.jpg"));
        await Find("Leaf", "The stomata of a leaf");
        Assert.EndsWith("Leaf_stomata.jpg", _web.Asked[^1].AbsolutePath);
    }

    [Fact]
    public async Task The_description_counts_and_small_words_do_not()
    {
        _web.Article = Answer(
            Image("Leaf 1.jpg", about: "This is what it was for, and how the two are in it"),
            Image("IMG 2.jpg", about: "<p>A <b>leaf</b> with its stomata</p>"));
        await Find("Leaf", "Stomata are in the leaf, and this is what they are for");
        Assert.EndsWith("IMG_2.jpg", _web.Asked[^1].AbsolutePath);
    }

    /// <summary>In many sentences most words are found by chance.</summary>
    [Fact]
    public async Task A_long_description_wins_nothing_by_its_length()
    {
        var many = string.Concat(Enumerable.Range(0, 120).Select(i => $"word{i} "));
        _web.Article = Answer(
            Image("One.jpg", about: $"{many} supply {many} demand"),
            Image("Two.jpg", about: "Supply and demand in equilibrium"));
        await Find("Supply and demand", "Where supply and demand meet, the price settles");
        Assert.EndsWith("Two.jpg", _web.Asked[^1].AbsolutePath);
    }

    /// <summary>A wrong picture is worse than none.</summary>
    [Fact]
    public async Task A_picture_of_something_else_is_not_taken()
    {
        _web.Article = Answer(Image("Portrait.jpg", about: "Somebody"));
        Assert.Null(await Find("Leaf", "The parts of it"));
    }

    [Theory]
    [InlineData("<a href=\"//x\" title=\"User:Ann\"><b>Ann</b> O&#39;Neil</a> &amp; <i>Bo</i>", "Ann O'Neil & Bo, CC BY-SA 4.0, Wikimedia Commons")]
    [InlineData("<div class=\"fn\">\nAnn</div><div>Bo</div>", "Ann Bo, CC BY-SA 4.0, Wikimedia Commons")]
    [InlineData("Unknown author<span style=\"display: none;\">Unknown author</span>", "Unknown author, CC BY-SA 4.0, Wikimedia Commons")]
    [InlineData("अनु &lt;3", "अनु <3, CC BY-SA 4.0, Wikimedia Commons")]
    [InlineData("Ann<script", "Ann, CC BY-SA 4.0, Wikimedia Commons")]
    [InlineData(" <span></span>&nbsp;", "CC BY-SA 4.0, Wikimedia Commons")]
    [InlineData(null, "CC BY-SA 4.0, Wikimedia Commons")]
    public async Task Credit_has_author_and_licence_as_plain_text(string? artist, string credit)
    {
        _web.Article = Answer(Image("Leaf.jpg", artist: artist));
        var found = await Find("Leaf", "A leaf");
        Assert.Equal((credit, "https://commons.wikimedia.org/wiki/File:Leaf.jpg"), (found!.Credit, found.Source));
    }

    [Fact]
    public async Task A_manyauthor_is_cut_and_the_licence_stays()
    {
        _web.Article = Answer(Image("Leaf.jpg", artist: string.Concat(Enumerable.Repeat("Somebody with names ", 400)) + "<b"));
        var credit = (await Find("Leaf", "A leaf"))!.Credit;
        Assert.InRange(credit.Length, 70, 90);
        Assert.EndsWith("…, CC BY-SA 4.0, Wikimedia Commons", credit);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://example.org/File:Leaf.jpg")]
    [InlineData("http://commons.wikimedia.org/wiki/File:Leaf.jpg")]
    public async Task A_strange_page_is_no_source(string page)
    {
        var image = Image("Leaf.jpg");
        image["imageinfo"]![0]!["descriptionurl"] = page;
        _web.Article = Answer(image);
        Assert.Null((await Find("Leaf", "A leaf"))!.Source);
    }

    [Theory]
    [InlineData("no article")]
    [InlineData("nothing usable")]
    [InlineData("not JSON")]
    [InlineData("another JSON")]
    [InlineData("an error in JSON")]
    [InlineData("429")]
    [InlineData("503")]
    [InlineData("offline")]
    [InlineData("time-out")]
    [InlineData("a huge answer")]
    [InlineData("no picture there")]
    [InlineData("not a picture")]
    [InlineData("half a picture")]
    [InlineData("a GIF")]
    [InlineData("a huge picture")]
    [InlineData("a huge picture that says so")]
    [InlineData("a redirect")]
    [InlineData("other host")]
    [InlineData("another name in front")]
    [InlineData("not encrypted")]
    [InlineData("another port")]
    public async Task Gives_null(string answer)
    {
        var image = Image("Leaf.jpg");
        void At(string address) => image["imageinfo"]![0]!["thumburl"] = address;
        HttpResponseMessage Status(int status) => new((HttpStatusCode)status) { Content = new StringContent("{}") };
        HttpResponseMessage Bytes(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        switch (answer)
        {
            case "no article": _web.Article = "{\"batchcomplete\":true}"; break;
            case "nothing usable": _web.Article = Answer(Image("Leaf icon.svg", "image/svg+xml")); break;
            case "not JSON": _web.Article = "<html>Too busy</html>"; break;
            case "another JSON": _web.Article = "{\"query\":{\"pages\":[7,null,{\"title\":8},{\"title\":\"File:Leaf.jpg\",\"imageinfo\":[]}]}}"; break;
            case "an error in JSON": _web.Article = "{\"error\":{\"code\":\"ratelimited\",\"info\":\"Later\"}}"; break;
            case "429": _web.Answers = _ => Status(429); break;
            case "503": _web.Answers = _ => Status(503); break;
            case "offline": _web.Answers = _ => throw new HttpRequestException("No such host"); break;
            case "time-out": _web.Delay = TimeSpan.FromMinutes(1); break;
            case "a huge answer": _web.Article = new string(' ', 5_000_000) + Answer(image); break;
            case "no picture there": _web.Picture = () => Status(404); break;
            case "not a picture": _web.Picture = () => Bytes("<html>Leaf</html>"u8.ToArray()); break;
            case "half a picture": _web.Picture = () => Bytes(StandInWeb.Png(900, 600)[..60]); break;
            case "a GIF": _web.Picture = () => Bytes(Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7")); break;
            case "a huge picture": _web.Picture = () => new(HttpStatusCode.OK) { Content = new StreamContent(new Endless()) }; break;
            case "a huge picture that says so":
                _web.Picture = () =>
                {
                    var huge = Bytes(StandInWeb.Png(900, 600));
                    huge.Content.Headers.ContentLength = 9_000_000;
                    return huge;
                };
                break;
            case "a redirect":
                _web.Picture = () =>
                {
                    var moved = Status(302);
                    moved.Headers.Location = new("https://example.org/leaf.png");
                    return moved;
                };
                break;
            case "other host": At("https://example.org/Leaf.jpg"); break;
            case "another name in front": At("https://upload.wikimedia.org.example.org/Leaf.jpg"); break;
            case "not encrypted": At("http://upload.wikimedia.org/Leaf.jpg"); break;
            case "another port": At("https://upload.wikimedia.org:8443/Leaf.jpg"); break;
        }

        _web.Article ??= Answer(image);
        using var pictures = new WikipediaPictures(_web, answer == "time-out" ? TimeSpan.FromMilliseconds(100) : Long);
        Assert.Null(await pictures.FindAsync("Leaf", "A leaf", TestContext.Current.CancellationToken).WaitAsync(Long, TestContext.Current.CancellationToken));

        // The article and its lead picture, and then one thing more.
        Assert.InRange(_web.Asked.Count, 2, 3);
        Assert.DoesNotContain(_web.Asked, a => a.Host.EndsWith("example.org", StringComparison.Ordinal) || a.Port != 443);
        if (answer is "429" or "503" or "an error in JSON")
        {
            // Whoever is too busy is not asked again.
            Assert.Equal(2, _web.Asked.Count);
        }
    }

    [Fact]
    public async Task Without_such_an_article_the_nearest_title_is_asked_once()
    {
        _web.Nearest = """["krebbs cycle",["Citric acid cycle"],[""],["https://en.wikipedia.org/wiki/Citric_acid_cycle"]]""";
        _web.Articles["Citric acid cycle"] = Answer(Image("Citric acid cycle.jpg"));
        Assert.NotNull(await Find("krebbs cycle", "The steps of the cycle"));
        Assert.Equal(6, _web.Asked.Count);

        _web.Articles.Clear();
        _web.Asked.Clear();
        Assert.Null(await Find("krebbs cycle", "The steps of the cycle"));
        Assert.Equal(5, _web.Asked.Count);
    }

    [Fact]
    public async Task The_nearest_title_is_not_asked_when_it_is_the_same()
    {
        _web.Nearest = """["Leaf",["Leaf"],[""],[""]]""";
        Assert.Null(await Find("Leaf", "A leaf"));
        Assert.Equal(3, _web.Asked.Count);
    }

    [Fact]
    public async Task What_comes_is_an_opaque_PNG_of_at_most_1120()
    {
        _web.Article = Answer(Image("Leaf.jpg"));
        _web.Picture = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(StandInWeb.Png(2240, 1000)) };
        var found = await Find("Leaf", "A leaf");
        Assert.Equal((1120, 500), (found!.Width, found.Height));
        Assert.Equal((1120, 500, 0xFF336699), Look(found.Png));

        // Lines on nothing would be lost on a dark board.
        _web.Picture = () => new(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=")),
        };
        Assert.Equal((1, 1, 0xFFFFFFFF), Look((await Find("Leaf", "A leaf"))!.Png));
    }

    [Fact]
    public async Task Only_two_are_asked_for_at_a_time()
    {
        _web.Article = Answer(Image("Leaf.jpg"));
        _web.Delay = TimeSpan.FromMilliseconds(30);
        var found = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Find("Leaf", "A leaf")));
        Assert.All(found, Assert.NotNull);
        Assert.Equal(2, _web.MostAtOnce);
    }

    [Fact]
    public async Task Whoever_does_not_want_it_any_more_does_not_wait()
    {
        _web.Delay = TimeSpan.FromMinutes(1);
        using var cancel = new CancellationTokenSource();
        var finding = _pictures.FindAsync("Leaf", "A leaf", cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => finding.WaitAsync(Long, TestContext.Current.CancellationToken));
    }

    public void Dispose()
    {
        _pictures.Dispose();
        _web.Dispose();
    }

    private static string Stored(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "answers", $"{name}.json"));

    private static string Answer(params JsonObject[] images) =>
        new JsonObject { ["batchcomplete"] = true, ["query"] = new JsonObject { ["pages"] = new JsonArray([.. images]) } }.ToJsonString();

    private static JsonObject Image(
        string name, string mime = "image/jpeg", int width = 1800, int height = 1200, string? licence = "CC BY-SA 4.0", string? artist = "Ann", string? about = null)
    {
        var more = new JsonObject();
        foreach (var (key, value) in new[] { ("LicenseShortName", licence), ("Artist", artist), ("ImageDescription", about) })
        {
            if (value is not null)
            {
                more[key] = new JsonObject { ["value"] = value, ["source"] = "commons-desc-page" };
            }
        }

        var file = name.Replace(' ', '_');
        return new()
        {
            ["title"] = $"File:{name}",
            ["imageinfo"] = new JsonArray(new JsonObject
            {
                ["width"] = width, ["height"] = height, ["mime"] = mime, ["thumburl"] = $"{Upload}{file}", ["url"] = $"{Upload}original/{file}",
                ["descriptionurl"] = $"https://commons.wikimedia.org/wiki/File:{file}", ["extmetadata"] = more,
            }),
        };
    }

    /// <summary>The size, and the colour in the middle.</summary>
    private static unsafe (int Width, int Height, uint Middle) Look(byte[] png)
    {
        Assert.Equal("PNG"u8, png.AsSpan(1, 3));
        using var pictures = new IWICImagingFactory();
        using var file = new MemoryStream(png);
        using var decoder = pictures.CreateDecoderFromStream(file, DecodeOptions.CacheOnLoad);
        using var frame = decoder.GetFrame(0);
        using var plain = pictures.CreateFormatConverter();
        plain.Initialize(frame, PixelFormat.Format32bppBGRA, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
        var (width, height) = (plain.Size.Width, plain.Size.Height);
        var pixels = new uint[width * height];
        fixed (uint* to = pixels)
        {
            plain.CopyPixels((uint)(width * 4), (uint)(pixels.Length * 4), (nint)to);
        }

        return (width, height, pixels[((height / 2) * width) + (width / 2)]);
    }

    private Task<PictureData?> Find(string search, string caption) =>
        _pictures.FindAsync(search, caption, TestContext.Current.CancellationToken).WaitAsync(Long, TestContext.Current.CancellationToken);

    /// <summary>A server that never stops sending.</summary>
    private sealed class Endless : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count) => count;

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Takes the place of Wikipedia, and remembers what it was asked.</summary>
internal sealed class StandInWeb : HttpMessageHandler
{
    private int _atOnce;

    /// <summary>What it says of an article that is not in <see cref="Articles"/>.</summary>
    public string? Article { get; set; }

    public Dictionary<string, string> Articles { get; } = [];

    /// <summary>The file at the top of every article.</summary>
    public string? Lead { get; set; }

    public string Nearest { get; set; } = """["",[],[],[]]""";

    public Func<HttpResponseMessage> Picture { get; set; } = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Png(900, 600)) };

    /// <summary>In place of everything else.</summary>
    public Func<Uri, HttpResponseMessage>? Answers { get; set; }

    public TimeSpan Delay { get; set; }

    public List<Uri> Asked { get; } = [];

    public ConcurrentBag<string> Headers { get; } = [];

    public int MostAtOnce { get; private set; }

    /// <summary>Of one colour.</summary>
    public static byte[] Png(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2]) = (0x99, 0x66, 0x33);
        }

        return new CapturedFrame(pixels, width, height, width * 4, new("none", default, 1, true)).ToPng(width, height);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var address = request.RequestUri!;
        lock (Asked)
        {
            Asked.Add(address);
            MostAtOnce = Math.Max(MostAtOnce, ++_atOnce);
        }

        foreach (var (name, values) in request.Headers)
        {
            Headers.Add($"{name}: {string.Join(", ", values)}");
        }

        try
        {
            await Task.Delay(Delay, cancellationToken);
            if (Answers is not null)
            {
                return Answers(address);
            }

            if (address.Host != "en.wikipedia.org")
            {
                return Picture();
            }

            if (address.Query.Contains("action=opensearch", StringComparison.Ordinal))
            {
                return Json(Nearest);
            }

            if (address.Query.Contains("prop=pageimages", StringComparison.Ordinal))
            {
                return Json(Lead is null
                    ? """{"batchcomplete":true,"query":{"pages":[{"ns":0,"title":"Nobody","missing":true}]}}"""
                    : $$$"""{"batchcomplete":true,"query":{"pages":[{"pageid":1,"ns":0,"title":"Leaf","pageimage":"{{{Lead}}}"}]}}""");
            }

            var title = Uri.UnescapeDataString(address.Query.Split("titles=")[1].Split('&')[0]);
            return Json(Articles.GetValueOrDefault(title) ?? Article ?? "{\"batchcomplete\":true}");
        }
        finally
        {
            lock (Asked)
            {
                _atOnce--;
            }
        }
    }

    private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };
}
