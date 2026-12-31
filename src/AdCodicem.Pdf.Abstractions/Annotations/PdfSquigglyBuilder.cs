namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfSquiggly"/> a call at a time (<see cref="PdfSquiggly.CreateBuilder"/>), or from an instance (<see cref="PdfSquiggly.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfSquigglyBuilder : PdfColoredAnnotationBuilder<PdfSquigglyBuilder>
{
    internal PdfSquigglyBuilder(PdfSquiggly squiggly)
        : base(squiggly)
    {
    }

    /// <summary>Gives the zigzag underline as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfSquiggly Build() => (PdfSquiggly)Spec;
}
