using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the builders of every shape but freehand strokes have (<see cref="PdfFilledShape"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
/// <typeparam name="TBuilder">The builder, which each call gives back.</typeparam>
public abstract class PdfFilledShapeBuilder<TBuilder> : PdfShapeBuilder<TBuilder>
    where TBuilder : PdfFilledShapeBuilder<TBuilder>
{
    private protected PdfFilledShapeBuilder(PdfFilledShape shape)
        : base(shape)
    {
    }

    /// <summary>Draws the line without a break, the default (<see cref="PdfFilledShape.LineStyle"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder Solid()
    {
        Spec = (PdfFilledShape)Spec with { LineStyle = PdfLineStyle.Solid };
        return Self;
    }

    /// <summary>Draws the line in dashes (<see cref="PdfFilledShape.LineStyle"/>).</summary>
    /// <param name="on">How long each dash is, in points.</param>
    /// <param name="off">How long the gap between two is, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjectException">One of them is no length (<see cref="PdfLength"/>).</exception>
    public TBuilder Dashed(double on, double off)
    {
        Spec = (PdfFilledShape)Spec with { LineStyle = PdfLineStyle.Dashed(on, off) };
        return Self;
    }

    /// <summary>Paints nothing inside, the default (<see cref="PdfFilledShape.Fill"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder Unfilled()
    {
        Spec = (PdfFilledShape)Spec with { Fill = null };
        return Self;
    }

    /// <summary>Sets <see cref="PdfFilledShape.Fill"/>.</summary>
    /// <param name="color">The color inside.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public TBuilder Filled(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        Spec = (PdfFilledShape)Spec with { Fill = color };
        return Self;
    }
}
