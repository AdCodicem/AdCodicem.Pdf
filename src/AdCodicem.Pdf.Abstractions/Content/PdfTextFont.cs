using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>What a text is drawn with: a <see cref="PdfFamilyTextFont"/>, or a <see cref="PdfStandardTextFont"/>.</summary>
public closed record PdfTextFont
{
    /// <summary>Gives the font that is the first of <paramref name="families"/> to have what a text asks for.</summary>
    /// <param name="families">The families, the preferred one first, generic ones included.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentException">No family is given, or one is the default value.</exception>
    public static PdfTextFont OfFamily(params ReadOnlySpan<PdfFontFamily> families) => new PdfFamilyTextFont(families);

    /// <summary>Gives one of the 14 fonts every reader has, which the document does not embed.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentException"><paramref name="font"/> is the default value.</exception>
    public static PdfTextFont Standard(PdfStandardFont font) => new PdfStandardTextFont(font);
}
