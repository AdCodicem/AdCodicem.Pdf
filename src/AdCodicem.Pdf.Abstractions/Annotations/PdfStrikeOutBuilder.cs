namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfStrikeOut"/> a call at a time (<see cref="PdfStrikeOut.CreateBuilder"/>), or from an instance (<see cref="PdfStrikeOut.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfStrikeOutBuilder : PdfColoredAnnotationBuilder<PdfStrikeOutBuilder>
{
    internal PdfStrikeOutBuilder(PdfStrikeOut strikeOut)
        : base(strikeOut)
    {
    }

    /// <summary>Gives the strike-out as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfStrikeOut Build() => (PdfStrikeOut)Spec;
}
