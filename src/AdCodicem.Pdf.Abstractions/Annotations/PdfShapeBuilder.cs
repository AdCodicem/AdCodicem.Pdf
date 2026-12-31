using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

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
    /// <exception cref="ValueObjectException"><paramref name="width"/> is no length (<see cref="PdfLength"/>).</exception>
    public TBuilder Outlined(double width)
    {
        Spec = (PdfShape)Spec with { LineWidth = (PdfLength)width };
        return Self;
    }
}
