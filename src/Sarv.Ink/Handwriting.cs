using System.Globalization;
using System.Text;
using Vortice.DirectWrite;

namespace Sarv.Ink;

/// <summary>
/// The handwriting font, which has both Latin and Devanagari letters, and other fonts for the signs it lacks. The font
/// comes with the program and is not installed in Windows.
/// </summary>
public sealed class Handwriting
{
    private const string Main = "Kalam";
    private const string English = "en-us";

    // In the order they are tried. The first two are handwriting and Hindi; the others have signs.
    private static readonly string[] Others = ["Segoe Print", "Nirmala UI", "Segoe UI", "Segoe UI Symbol"];
    private static readonly Lazy<Handwriting> One = new(() => new(Path.Combine(AppContext.BaseDirectory, "fonts")));

    private readonly IDWriteFactory5 _writing = DWrite.DWriteCreateFactory<IDWriteFactory5>();
    private readonly IDWriteFontCollection _own;
    private readonly IDWriteFontCollection _installed;
    private readonly Dictionary<string, Face> _faces = [];

    private Handwriting(string folder)
    {
        using var builder = _writing.CreateFontSetBuilder();
        foreach (var file in Directory.EnumerateFiles(folder, "*.ttf"))
        {
            using var font = _writing.CreateFontFileReference(file);
            builder.AddFontFile(font);
        }

        using var set = builder.CreateFontSet();
        _own = _writing.CreateFontCollectionFromFontSet(set);
        _installed = _writing.GetSystemFontCollection(false);
        Add(Main, _own);
        foreach (var name in Others)
        {
            Add(name, _installed);
        }
    }

    /// <summary>Any thread may use it.</summary>
    public static Handwriting Shared => One.Value;

    /// <summary>How far below the top of a line the middle of its capital letters is, as a share of the text's size.</summary>
    internal double MiddleOfLine => _faces[Main].Ascent - (_faces[Main].LetterHeight / 2);

    /// <summary>
    /// Which font writes which part of the text. It is chosen for whole written units, because letters that join must
    /// come from one font.
    /// </summary>
    public IReadOnlyList<(string Text, string Font)> Fonts(string text)
    {
        var parts = new List<(string Text, string Font)>();
        foreach (var unit in TextReveal.Units(text))
        {
            var font = _faces.Keys.FirstOrDefault(name => Has(name, unit)) ?? Main;
            if (parts.Count > 0 && parts[^1].Font == font)
            {
                parts[^1] = (parts[^1].Text + unit, font);
            }
            else
            {
                parts.Add((unit, font));
            }
        }

        return parts;
    }

    internal bool Has(string font, string text) =>
        text.EnumerateRunes().All(r => Rune.IsWhiteSpace(r) || Rune.GetUnicodeCategory(r) == UnicodeCategory.Format || _faces[font].Font.HasCharacter((uint)r.Value));

    internal IDWriteTextLayout Layout(string text, double size, double lineWidth)
    {
        using var format = _writing.CreateTextFormat(Main, _own, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, (float)size, English);
        var main = _faces[Main];

        // Other fonts would otherwise push their line down.
        format.SetLineSpacing(LineSpacingMethod.Uniform, (float)(size * main.Line), (float)(size * main.Ascent));
        var layout = _writing.CreateTextLayout(text, format, (float)lineWidth, 10000);
        var at = 0;
        foreach (var (part, font) in Fonts(text))
        {
            if (font != Main)
            {
                var range = new TextRange((uint)at, (uint)part.Length);
                layout.SetFontCollection(_installed, range);
                layout.SetFontFamilyName(font, range);
                layout.SetFontSize((float)(size * main.LetterHeight / _faces[font].LetterHeight), range);
            }

            at += part.Length;
        }

        return layout;
    }

    private void Add(string name, IDWriteFontCollection from)
    {
        if (!from.FindFamilyName(name, out var index))
        {
            return;
        }

        using var family = from.GetFontFamily(index);
        var font = family.GetFirstMatchingFont(FontWeight.Normal, FontStretch.Normal, FontStyle.Normal);
        var sizes = font.Metrics;
        double Share(double units) => units / sizes.DesignUnitsPerEm;
        _faces[name] = new(font, Share(sizes.CapHeight), Share(sizes.Ascent), Share(sizes.Ascent + sizes.Descent + sizes.LineGap));
    }

    /// <summary>Sizes are shares of the font's size.</summary>
    private sealed record Face(IDWriteFont Font, double LetterHeight, double Ascent, double Line);
}
