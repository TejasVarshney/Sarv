using System.Globalization;
using System.Text;
using Sarv.Core.Boards;

namespace Sarv.Board;

/// <summary>Writes pictures as the pages of a PDF, each filling its page. Any program for PDFs reads what is used here.</summary>
public static class PdfWriter
{
    /// <summary>The longer side of an A4 sheet, in the units of a PDF: 72 to an inch. So a page is printed as it is.</summary>
    private const double LongSide = 842;

    public static void Write(Stream to, IReadOnlyList<(byte[] Jpeg, int Width, int Height)> pages)
    {
        ArgumentOutOfRangeException.ThrowIfZero(pages.Count);
        long written = 0;
        var places = new List<long>();

        // The line of strange letters tells other programs that this is no text.
        Put($"%PDF-1.7\n%{ExportMark.Words}\n%");
        PutBytes([0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        // First the catalogue and the list of pages, then three objects for each page.
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(' ', pages.Select((_, i) => $"{PageObject(i)} 0 R"))}] >>");
        for (var i = 0; i < pages.Count; i++)
        {
            var (jpeg, width, height) = pages[i];
            var unit = LongSide / Math.Max(width, height);
            var (wide, tall) = (Number(width * unit), Number(height * unit));
            var (page, drawing) = (PageObject(i), $"q {wide} 0 0 {tall} 0 0 cm /Board Do Q");
            Object($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {wide} {tall}] /Resources << /XObject << /Board {page + 2} 0 R >> >> /Contents {page + 1} 0 R >>");
            Object($"<< /Length {drawing.Length} >>", Encoding.ASCII.GetBytes(drawing));
            Object($"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>", jpeg);
        }

        // Each line of this table has exactly 20 letters. The first is for objects that were taken away.
        var table = written;
        Put($"xref\n0 {places.Count + 1}\n0000000000 65535 f \n");
        foreach (var place in places)
        {
            Put($"{place:D10} 00000 n \n");
        }

        Put($"trailer\n<< /Size {places.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");

        static int PageObject(int page) => 3 + (page * 3);

        static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        void Object(string words, byte[]? stream = null)
        {
            places.Add(written);
            Put($"{places.Count} 0 obj\n{words}\n");
            if (stream is not null)
            {
                Put("stream\n");
                PutBytes(stream);
                Put("\nendstream\n");
            }

            Put("endobj\n");
        }

        void Put(string text) => PutBytes(Encoding.ASCII.GetBytes(text));

        void PutBytes(byte[] bytes)
        {
            to.Write(bytes);
            written += bytes.Length;
        }
    }
}
