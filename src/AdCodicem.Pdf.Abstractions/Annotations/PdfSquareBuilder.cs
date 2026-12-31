namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfSquare"/> a call at a time (<see cref="PdfSquare.CreateBuilder"/>), or from an instance (<see cref="PdfSquare.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfSquareBuilder : PdfFilledShapeBuilder<PdfSquareBuilder>
{
    internal PdfSquareBuilder(PdfSquare shape)
        : base(shape)
    {
    }

    /// <summary>Gives the rectangle as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfSquare Build() => (PdfSquare)Spec;
}
