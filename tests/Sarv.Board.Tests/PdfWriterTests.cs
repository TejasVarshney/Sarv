using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Sarv.Board.Tests;

public sealed partial class PdfWriterTests
{
    [Fact]
    public async Task A_pdf_has_a_page_for_each_page()
    {
        using var file = new MemoryStream();

        // As when something else is in the stream already: its places count from the beginning of the PDF.
        PdfWriter.Write(file, [Page(300, 200), Page(200, 400)]);
        var text = Encoding.Latin1.GetString(file.ToArray());
        Assert.StartsWith("%PDF-1.7\n", text);
        Assert.Contains("/Count 2", text);

        var start = int.Parse(StartOfTable().Match(text).Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.Equal("xref", text.Substring(start, 4));
        var places = Places().Matches(text[start..]).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(8, places.Count);
        Assert.All(places.Index(), p => Assert.Equal($"{p.Index + 1} 0 obj\n", text.Substring(p.Item, 8)));
        Assert.All(Streams().Matches(text), m => Assert.Equal("\nendstream", text.Substring(m.Index + m.Length + int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), 10)));

        // Windows gives sizes in units of 1/96 inch. The longer side of each is that of A4.
        var pdf = await Open(file);
        Assert.Equal(2u, pdf.PageCount);
        using var wide = pdf.GetPage(0);
        using var tall = pdf.GetPage(1);
        Assert.Equal((1123, 748), (Math.Round(wide.Size.Width), Math.Round(wide.Size.Height)));
        Assert.Equal((561, 1123), (Math.Round(tall.Size.Width), Math.Round(tall.Size.Height)));
    }

    [Fact]
    public async Task A_page_shows_its_picture_from_edge_to_edge_and_not_upside_down()
    {
        // Red above, blue below.
        var picture = new PagePicture(300, 200, [.. Enumerable.Range(0, 300 * 200).SelectMany(i => i < 300 * 100 ? new byte[] { 0, 0, 255, 255 } : [255, 0, 0, 255])]);
        using var file = new MemoryStream();
        PdfWriter.Write(file, [(picture.Jpeg(), 300, 200)]);
        using var page = (await Open(file)).GetPage(0);
        using var drawn = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(drawn, new() { DestinationWidth = 300, DestinationHeight = 200 });
        var pixels = (await (await BitmapDecoder.CreateAsync(drawn)).GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)).DetachPixelData();
        Assert.All(new[] { (5, 5), (294, 5), (150, 50) }, p => Assert.True(At(p).Red > 240 && At(p).Blue < 15, $"{p}: {At(p)}"));
        Assert.All(new[] { (5, 194), (294, 194), (150, 150) }, p => Assert.True(At(p).Blue > 240 && At(p).Red < 15, $"{p}: {At(p)}"));

        (byte Red, byte Blue) At((int X, int Y) p) => (pixels[(((p.Y * 300) + p.X) * 4) + 2], pixels[((p.Y * 300) + p.X) * 4]);
    }

    [Fact]
    public void A_pdf_without_pages_is_refused() => Assert.Throws<ArgumentOutOfRangeException>(() => PdfWriter.Write(new MemoryStream(), []));

    private static (byte[], int, int) Page(int width, int height) => (new PagePicture(width, height, new byte[width * height * 4]).Jpeg(), width, height);

    private static async Task<PdfDocument> Open(MemoryStream file)
    {
        var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(file.ToArray().AsBuffer());
        return await PdfDocument.LoadFromStreamAsync(stream);
    }

    [GeneratedRegex(@"startxref\n(\d+)\n%%EOF\n$")]
    private static partial Regex StartOfTable();

    [GeneratedRegex(@"(?m)^(\d{10}) 00000 n $")]
    private static partial Regex Places();

    [GeneratedRegex(@"/Length (\d+) >>\nstream\n")]
    private static partial Regex Streams();
}
