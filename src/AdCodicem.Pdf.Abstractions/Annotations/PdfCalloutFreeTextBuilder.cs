using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfCalloutFreeText"/> a call at a time (<see cref="PdfCalloutFreeText.CreateBuilder"/>), or from an instance (<see cref="PdfCalloutFreeText.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfCalloutFreeTextBuilder
{
    private PdfCalloutFreeText _callout;

    internal PdfCalloutFreeTextBuilder(PdfCalloutFreeText callout) => _callout = callout;

    /// <summary>Sets <see cref="PdfCalloutFreeText.Ending"/>.</summary>
    /// <param name="ending">What the line is ended with at its tip.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="ending"/> is its type's default.</exception>
    public PdfCalloutFreeTextBuilder EndedBy(PdfLineEnding ending)
    {
        _callout = _callout with { Ending = ending };
        return this;
    }

    /// <summary>Sets <see cref="PdfCalloutFreeText.Color"/>.</summary>
    /// <param name="color">The color of the line and of its ending.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfCalloutFreeTextBuilder Colored(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        _callout = _callout with { Color = color };
        return this;
    }

    /// <summary>Gives the callout as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfCalloutFreeText Build() => _callout;
}
