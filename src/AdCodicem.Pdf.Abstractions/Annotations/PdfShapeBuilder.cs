namespace AdCodicem.Pdf.Annotations;

/// <summary>What the builders of every shape have (<see cref="PdfShape"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
/// <typeparam name="TBuilder">The builder, which each call gives back.</typeparam>
public abstract class PdfShapeBuilder<TBuilder> : PdfColoredAnnotationBuilder<TBuilder>
    where TBuilder : PdfShapeBuilder<TBuilder>
{
    private protected PdfShapeBuilder(PdfShape shape)
        : base(shape)
    {
    }

    /// <summary>Sets <see cref="PdfShape.LineWidth"/>.</summary>
    /// <param name="width">How thick the line is, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is not above 0, or is no finite number a reader holds.</exception>
    public TBuilder Outlined(double width)
    {
        Spec = (PdfShape)Spec with { LineWidth = width };
        return Self;
    }
}
