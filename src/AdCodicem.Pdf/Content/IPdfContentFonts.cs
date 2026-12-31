using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>The fonts content names, through the resources it is drawn with.</summary>
internal interface IPdfContentFonts
{
    /// <summary>Gives the font named <paramref name="name"/>, or null where there is none.</summary>
    ShownFont? Font(PdfName name);

    /// <summary>Gives the font and the size the graphics state parameters named <paramref name="name"/> set, or null where they set none.</summary>
    (ShownFont? Font, double Size)? StateFont(PdfName name);
}
