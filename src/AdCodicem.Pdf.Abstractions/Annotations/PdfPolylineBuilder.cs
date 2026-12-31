namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfPolyline"/> a call at a time (<see cref="PdfPolyline.CreateBuilder"/>), or from an instance (<see cref="PdfPolyline.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfPolylineBuilder : PdfFilledShapeBuilder<PdfPolylineBuilder>
{
    internal PdfPolylineBuilder(PdfPolyline shape)
        : base(shape)
    {
    }

    /// <summary>Sets <see cref="PdfPolyline.StartEnding"/>.</summary>
    /// <param name="ending">What it is ended with at its first point, one of those <see cref="PdfLineEnding"/> names.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="ending"/> is no ending the standard lists.</exception>
    public PdfPolylineBuilder StartingIn(PdfLineEnding ending)
    {
        Spec = (PdfPolyline)Spec with { StartEnding = ending };
        return this;
    }

    /// <summary>Sets <see cref="PdfPolyline.EndEnding"/>.</summary>
    /// <param name="ending">What it is ended with at its last point, one of those <see cref="PdfLineEnding"/> names.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="ending"/> is no ending the standard lists.</exception>
    public PdfPolylineBuilder EndingIn(PdfLineEnding ending)
    {
        Spec = (PdfPolyline)Spec with { EndEnding = ending };
        return this;
    }

    /// <summary>Gives the line as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfPolyline Build() => (PdfPolyline)Spec;
}
