using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A link, as the file has it.</summary>
public sealed record PdfLinkAnnotation : PdfAnnotation
{
    internal PdfLinkAnnotation()
    {
    }

    /// <summary>
    /// Gets the pieces of the page that are the link, its <c>/QuadPoints</c>, read as <see cref="PdfTextMarkupAnnotation.Quads"/> is. Empty where the file
    /// gives none: <see cref="PdfAnnotation.Area"/> is then the link.
    /// </summary>
    public IReadOnlyList<PdfQuad> Quads { get; internal init; } = ValueList<PdfQuad>.Empty;

    /// <summary>
    /// Gets where the link leads, its <c>/Dest</c> or its <c>/A</c>, read as <see cref="PdfOutlineItem.Target"/> is; null where the file does not say,
    /// says it as ISO 32000 does not define, or names a place on no page of the document, and past <see cref="PdfReaderLimits.MaxOutlineLength"/>
    /// for a long one, which is reported. An action whose place cannot be read is a <see cref="PdfOtherTarget"/>.
    /// </summary>
    public PdfLinkTarget? Target { get; internal init; }
}
