namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfPolygon"/> a call at a time (<see cref="PdfPolygon.CreateBuilder"/>), or from an instance (<see cref="PdfPolygon.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfPolygonBuilder : PdfFilledShapeBuilder<PdfPolygonBuilder>
{
    internal PdfPolygonBuilder(PdfPolygon shape)
        : base(shape)
    {
    }

    /// <summary>Gives the polygon as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfPolygon Build() => (PdfPolygon)Spec;
}
