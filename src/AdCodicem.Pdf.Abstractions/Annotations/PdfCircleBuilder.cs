namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfCircle"/> a call at a time (<see cref="PdfCircle.CreateBuilder"/>), or from an instance (<see cref="PdfCircle.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfCircleBuilder : PdfFilledShapeBuilder<PdfCircleBuilder>
{
    internal PdfCircleBuilder(PdfCircle shape)
        : base(shape)
    {
    }

    /// <summary>Gives the ellipse as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfCircle Build() => (PdfCircle)Spec;
}
