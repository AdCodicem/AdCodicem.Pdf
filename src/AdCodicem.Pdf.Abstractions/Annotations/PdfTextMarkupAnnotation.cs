namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation over pieces of lines of text, as the file has it: a highlight, an underline, a strike-out or a zigzag underline.</summary>
public closed record PdfTextMarkupAnnotation : PdfMarkupAnnotation
{
    private protected PdfTextMarkupAnnotation()
    {
    }

    /// <summary>
    /// Gets the pieces of lines the annotation lies over, its <c>/QuadPoints</c>, their corners named whichever order the file has them in; what is left
    /// over of groups of eight numbers is left out. Empty where the file gives none, or something else among the numbers.
    /// </summary>
    public IReadOnlyList<PdfQuad> Quads { get; internal init; } = ValueList<PdfQuad>.Empty;
}
