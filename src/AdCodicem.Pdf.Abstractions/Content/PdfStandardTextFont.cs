using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>One of the 14 fonts every reader has, never embedded: a case of <see cref="PdfTextFont"/>.</summary>
public sealed record PdfStandardTextFont : PdfTextFont
{
    /// <summary>Names the font.</summary>
    /// <param name="font">The font.</param>
    /// <exception cref="ArgumentException"><paramref name="font"/> is the default value.</exception>
    public PdfStandardTextFont(PdfStandardFont font)
    {
        if (font.Value.Length == 0)
        {
            throw new ArgumentException("The font is the default value, which names none of the 14.", nameof(font));
        }

        Font = font;
    }

    /// <summary>Gets the font.</summary>
    public PdfStandardFont Font { get; }

    /// <summary>Gives the font's name.</summary>
    /// <returns>The name.</returns>
    public override string ToString() => Font.ToString();
}
