using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>What an edit of a content stream decides: which of its marked-content sections, and of the XObjects it draws, stay.</summary>
internal interface IPdfContentEdit : IPdfContentFonts
{
    /// <summary>Says what becomes of a section that names a property list of the resources.</summary>
    /// <param name="tag">Its tag.</param>
    /// <param name="properties">The name of the property list.</param>
    PdfContentSection SectionOf(PdfName tag, PdfName properties);

    /// <summary>Gives the number the structure tree knows a section by, where the property list named <paramref name="properties"/> has one.</summary>
    int? MarkOf(PdfName properties);

    /// <summary>Says whether the XObject named <paramref name="name"/> is still drawn where the content draws it.</summary>
    /// <param name="name">Its name.</param>
    bool Draws(PdfName name);
}
