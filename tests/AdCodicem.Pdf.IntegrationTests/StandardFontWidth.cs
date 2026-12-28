using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What a producer wrote of a standard font it did not embed, beside what the library holds of it.</summary>
/// <param name="Font">The font's name.</param>
/// <param name="Code">A code the producer gives a width.</param>
/// <param name="Theirs">That width.</param>
/// <param name="Ours">The library's, in the encoding the font's dictionary says.</param>
internal sealed record StandardFontWidth(string Font, int Code, double Theirs, int Ours)
{
    /// <summary>Gives every width the simple standard fonts of <paramref name="file"/> have, for the codes that show a glyph; 0 says a producer knew the code unused.</summary>
    public static List<StandardFontWidth> Of(string file)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var widths = new List<StandardFontWidth>();

        foreach (var number in document.ObjectNumbers)
        {
            if (document.GetObject(number) is PdfDictionary font && font.GetName(PdfName.Get("BaseFont"))?.Value is { } name
                && StandardFontMetrics.Find(name) is { } metrics && font.GetArray(PdfName.Get("Widths")) is { } theirs
                && font.GetInteger(PdfName.Get("FirstChar")) is { } first && font.GetDictionary(PdfName.Get("FontDescriptor"))?.ContainsKey(PdfName.Get("FontFile")) != true)
            {
                var glyphs = Glyphs(font.Get(PdfName.Get("Encoding")), metrics);

                for (var i = 0; i < theirs.Count; i++)
                {
                    if (theirs[i].AsNumber() is { } width and not 0 && glyphs[(int)first + i] is >= 0 and var glyph)
                    {
                        widths.Add(new StandardFontWidth(name, (int)first + i, width, metrics.WidthOf(glyph)));
                    }
                }
            }
        }

        return widths;
    }

    /// <summary>Gives the glyph of each code (ISO 32000-1, 9.6.6.1): the base encoding's, or the font's own, and the differences.</summary>
    private static int[] Glyphs(PdfObject? encoding, StandardFontMetrics metrics)
    {
        var name = (encoding as PdfName ?? (encoding as PdfDictionary)?.GetName(PdfName.Get("BaseEncoding")))?.Value;
        var table = name switch
        {
            "WinAnsiEncoding" => SimpleEncoding.WinAnsi,
            "MacRomanEncoding" => SimpleEncoding.MacRoman,
            _ => metrics.Glyphs == StandardGlyphs.Latin ? SimpleEncoding.Standard : metrics.Encoding,
        };
        var glyphs = Enumerable.Range(0, 256).Select(code => table.GlyphOf((byte)code)).ToArray();
        var next = 0;

        foreach (var entry in (encoding as PdfDictionary)?.GetArray(PdfName.Get("Differences")) ?? [])
        {
            if (entry is PdfInteger code)
            {
                next = (int)code.Value;
            }
            else if (entry is PdfName glyph)
            {
                glyphs[next++] = metrics.Glyphs.Names.IndexOf(glyph.Value);
            }
        }

        return glyphs;
    }
}
