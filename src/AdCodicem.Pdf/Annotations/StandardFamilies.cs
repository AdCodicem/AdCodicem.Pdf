using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the names programs give the standard fonts say of them: of their family, their weight and their slant.</summary>
internal static class StandardFamilies
{
    /// <summary>Gives the generic family a name says, of its own or by that of a standard font, as programs write it; null for any other.</summary>
    public static PdfFontFamily? Of(PdfFontFamily family) => family.Value.ToUpperInvariant() switch
    {
        "SANS-SERIF" or "ARIAL" or "ARIALMT" or "HELVETICA" or "HELV" => PdfFontFamily.SansSerif,
        "SERIF" or "TIMES" or "TIMES NEW ROMAN" or "TIMESNEWROMAN" or "TIMESNEWROMANPSMT" or "TIMES-ROMAN" or "TIRO" => PdfFontFamily.Serif,
        "MONOSPACE" or "COURIER" or "COURIER NEW" or "COURIERNEW" or "COURIERNEWPSMT" or "COUR" => PdfFontFamily.Monospace,
        _ => null,
    };

    /// <summary>
    /// Gives what the name of a font a default appearance sets says of it, as viewers name the standard ones: in full (<c>Times-BoldItalic</c>), or in the
    /// four letters of Acrobat's own resources (<c>HeBo</c>, <c>TiIt</c>, <c>CoBO</c>). Null for any other, which only the form may tell of.
    /// </summary>
    public static (PdfFontFamily Family, PdfFontWeight Weight, PdfFontSlope Slope)? OfFont(string name)
    {
        PdfFontFamily? family = Starts("Ti") ? PdfFontFamily.Serif
            : Starts("Co") ? PdfFontFamily.Monospace
            : Starts("He") || Starts("Ar") ? PdfFontFamily.SansSerif
            : null;

        if (family is not { } known)
        {
            return null;
        }

        // Upper and lower case part the bold (Bo) from the bold that leans (BO).
        var (isBold, leans) = name.Length == 4
            ? name.AsSpan(2) switch
            {
                "Bo" => (true, false),
                "BO" or "BI" => (true, true),
                "It" or "Ob" => (false, true),
                _ => (false, false),
            }
            : (Has("Bold"), Has("Italic") || Has("Oblique"));

        return (known, isBold ? PdfFontWeight.Bold : PdfFontWeight.Regular, !leans ? PdfFontSlope.Upright : known == PdfFontFamily.Serif ? PdfFontSlope.Italic : PdfFontSlope.Oblique);

        bool Starts(string start) => name.StartsWith(start, StringComparison.OrdinalIgnoreCase);

        bool Has(string word) => name.Contains(word, StringComparison.OrdinalIgnoreCase);
    }
}
