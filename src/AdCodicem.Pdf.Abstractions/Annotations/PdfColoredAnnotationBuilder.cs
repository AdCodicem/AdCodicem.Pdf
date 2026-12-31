using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the builders of the annotations drawn in one color have (<see cref="PdfColoredAnnotationSpec"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
/// <typeparam name="TBuilder">The builder, which each call gives back.</typeparam>
public abstract class PdfColoredAnnotationBuilder<TBuilder> : PdfMarkupAnnotationBuilder<TBuilder>
    where TBuilder : PdfColoredAnnotationBuilder<TBuilder>
{
    private protected PdfColoredAnnotationBuilder(PdfColoredAnnotationSpec spec)
        : base(spec)
    {
    }

    /// <summary>Sets <see cref="PdfColoredAnnotationSpec.Color"/>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public TBuilder Colored(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        Spec = (PdfColoredAnnotationSpec)Spec with { Color = color };
        return Self;
    }
}
