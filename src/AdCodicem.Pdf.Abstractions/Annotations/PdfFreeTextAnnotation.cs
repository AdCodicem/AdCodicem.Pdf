namespace AdCodicem.Pdf.Annotations;

/// <summary>Text written on the page, as the file has it: <see cref="PdfAnnotation.Contents"/> is that text.</summary>
public sealed record PdfFreeTextAnnotation : PdfMarkupAnnotation
{
    internal PdfFreeTextAnnotation()
    {
    }

    /// <summary>Gets a value indicating whether the text was typed on the page, with no frame (<c>/IT /FreeTextTypeWriter</c>).</summary>
    public bool IsTypewritten { get; internal init; }

    /// <summary>
    /// Gets the line that ties the text to what it is about, its <c>/CL</c>: from the point it shows to the text, by a bend where there are three points.
    /// Empty where there is none.
    /// </summary>
    public IReadOnlyList<PdfPoint> Callout { get; internal init; } = ValueList<PdfPoint>.Empty;

    /// <summary>Gets what the line of <see cref="Callout"/> is ended with at the point it shows; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding CalloutEnding { get; internal init; } = PdfLineEnding.None;
}
