namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfHighlight"/> a call at a time (<see cref="PdfHighlight.CreateBuilder"/>), or from an instance (<see cref="PdfHighlight.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfHighlightBuilder : PdfColoredAnnotationBuilder<PdfHighlightBuilder>
{
    internal PdfHighlightBuilder(PdfHighlight highlight)
        : base(highlight)
    {
    }

    /// <summary>Gives the highlight as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfHighlight Build() => (PdfHighlight)Spec;
}
