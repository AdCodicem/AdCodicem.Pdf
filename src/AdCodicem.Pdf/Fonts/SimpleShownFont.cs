using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>A Type 1, TrueType or Type 3 font, each of whose codes is a byte.</summary>
internal sealed class SimpleShownFont : ShownFont
{
    private static readonly PdfName Type3 = PdfName.Get("Type3");
    private static readonly PdfName FirstChar = PdfName.Get("FirstChar");
    private static readonly PdfName Widths = PdfName.Get("Widths");
    private static readonly PdfName FontDescriptor = PdfName.Get("FontDescriptor");
    private static readonly PdfName MissingWidth = PdfName.Get("MissingWidth");
    private static readonly PdfName FontMatrix = PdfName.Get("FontMatrix");
    private static readonly PdfName BaseFont = PdfName.Get("BaseFont");
    private static readonly PdfName Encoding = PdfName.Get("Encoding");
    private static readonly PdfName BaseEncoding = PdfName.Get("BaseEncoding");
    private static readonly PdfName Differences = PdfName.Get("Differences");

    /// <summary>The displacement of each code for a font of size 1; not a number where nothing says it.</summary>
    private readonly double[] _advances = new double[256];

    /// <summary>Reads the font.</summary>
    public SimpleShownFont(PdfDictionary font)
    {
        // A Type 3 font's widths are in its glyphs' own space (ISO 32000-1, 9.6.5), every other's in thousandths.
        var scale = font.GetName(PdfName.Subtype) == Type3 && font.GetArray(FontMatrix) is { Count: > 0 } matrix && matrix[0].AsNumber() is { } across ? across : 0.001;

        if (font.GetArray(Widths) is { } widths)
        {
            var missing = font.GetDictionary(FontDescriptor).GetNumber(MissingWidth, 0);
            var first = font.GetInteger(FirstChar, 0);

            for (var code = 0; code < _advances.Length; code++)
            {
                var index = code - first;
                _advances[code] = scale * (index >= 0 && index < widths.Count && widths[(int)index].AsNumber() is { } width ? width : missing);
            }
        }
        else if (font.GetName(BaseFont) is { } name && StandardFontMetrics.Find(name.Value) is { } metrics)
        {
            FillStandard(metrics, font.Get(Encoding));
        }
        else
        {
            Array.Fill(_advances, double.NaN);
        }
    }

    /// <inheritdoc/>
    public override TextAdvance Measure(ReadOnlySpan<byte> codes)
    {
        var (sum, spaces, isKnown) = (0d, 0, true);

        foreach (var code in codes)
        {
            var advance = _advances[code];
            isKnown &= !double.IsNaN(advance);
            sum += double.IsNaN(advance) ? 0 : advance;
            spaces += code == ' ' ? 1 : 0;
        }

        return new TextAdvance(sum, codes.Length, spaces, isKnown);
    }

    /// <summary>Fills the widths of one of the standard 14, which may give none.</summary>
    private void FillStandard(StandardFontMetrics metrics, PdfObject? encoding)
    {
        var given = encoding as PdfDictionary;
        var named = (given is null ? encoding as PdfName : given.GetName(BaseEncoding))?.Value;
        var codes = metrics.Glyphs != StandardGlyphs.Latin ? metrics.Encoding
            : named == SimpleEncoding.WinAnsi.Name ? SimpleEncoding.WinAnsi
            : named == SimpleEncoding.MacRoman.Name ? SimpleEncoding.MacRoman
            : SimpleEncoding.Standard;

        for (var code = 0; code < _advances.Length; code++)
        {
            // What no glyph is shown for, a viewer shows as its own font has it.
            _advances[code] = codes.GlyphOf((byte)code) is >= 0 and var glyph ? metrics.WidthOf(glyph) / 1000d : double.NaN;
        }

        if (given.GetArray(Differences) is not { } differences)
        {
            return;
        }

        var at = 0L;

        for (var i = 0; i < differences.Count; i++)
        {
            switch (differences.Resolved(i))
            {
                case PdfInteger code:
                    at = code.Value;
                    break;
                case PdfName glyph:
                    if (at is >= 0 and < 256)
                    {
                        _advances[at] = metrics.Glyphs.Names.IndexOf(glyph.Value) is >= 0 and var index ? metrics.WidthOf(index) / 1000d : double.NaN;
                    }

                    at++;
                    break;
                default:
                    break;
            }
        }
    }
}
