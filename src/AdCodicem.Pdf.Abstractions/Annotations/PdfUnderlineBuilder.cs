namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfUnderline"/> a call at a time (<see cref="PdfUnderline.CreateBuilder"/>), or from an instance (<see cref="PdfUnderline.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfUnderlineBuilder : PdfColoredAnnotationBuilder<PdfUnderlineBuilder>
{
    internal PdfUnderlineBuilder(PdfUnderline underline)
        : base(underline)
    {
    }

    /// <summary>Gives the underline as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfUnderline Build() => (PdfUnderline)Spec;
}
