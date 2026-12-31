namespace AdCodicem.Pdf.Annotations;

/// <summary>What someone asks to take out of the page, as the file has it: until it is applied, the page still holds it.</summary>
public sealed record PdfRedactAnnotation : PdfMarkupAnnotation
{
    internal PdfRedactAnnotation()
    {
    }

    /// <summary>
    /// Gets the pieces of the page to take out, its <c>/QuadPoints</c>, read as <see cref="PdfTextMarkupAnnotation.Quads"/> is. Empty where the file gives
    /// none: <see cref="PdfAnnotation.Area"/> is then to be taken out.
    /// </summary>
    public IReadOnlyList<PdfQuad> Quads { get; internal init; } = ValueList<PdfQuad>.Empty;

    /// <summary>Gets the text to put in its place, its <c>/OverlayText</c>; null for none.</summary>
    public string? OverlayText { get; internal init; }
}
