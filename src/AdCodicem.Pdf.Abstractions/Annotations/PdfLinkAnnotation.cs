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
}
