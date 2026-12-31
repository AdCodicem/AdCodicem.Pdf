namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfInk"/> a call at a time (<see cref="PdfInk.CreateBuilder"/>), or from an instance (<see cref="PdfInk.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfInkBuilder : PdfShapeBuilder<PdfInkBuilder>
{
    internal PdfInkBuilder(PdfInk shape)
        : base(shape)
    {
    }

    /// <summary>Gives the strokes as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfInk Build() => (PdfInk)Spec;
}
