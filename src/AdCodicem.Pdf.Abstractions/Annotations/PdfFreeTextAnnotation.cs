using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Text written on the page, as the file has it: <see cref="PdfAnnotation.Contents"/> is that text.</summary>
public sealed record PdfFreeTextAnnotation : PdfMarkupAnnotation
{
    internal PdfFreeTextAnnotation()
    {
    }

    /// <summary>Gets a value indicating whether the text was typed on the page, with no frame (<c>/IT /FreeTextTypeWriter</c>).</summary>
    public bool IsTypewritten { get; internal init; }

    /// <summary>Gets the line that ties the text to what it is about; null where the file does not make the text a callout (<c>/IT /FreeTextCallout</c>), gives no line, or one of neither two points nor three.</summary>
    public PdfCallout? Callout { get; internal init; }

    /// <summary>
    /// Gets where the text of a callout is within <see cref="PdfAnnotation.Area"/>, which holds its line too: that area less the <c>/RD</c> of the file; null for a
    /// free text that has no line, and where the file does not say.
    /// </summary>
    internal PdfRectangle? TextArea { get; init; }
}
