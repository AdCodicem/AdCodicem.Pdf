namespace AdCodicem.Pdf.Annotations;

/// <summary>Text written on the page, as the file has it: <see cref="PdfAnnotation.Contents"/> is that text.</summary>
public sealed record PdfFreeTextAnnotation : PdfMarkupAnnotation
{
    internal PdfFreeTextAnnotation()
    {
    }

    /// <summary>Gets a value indicating whether the text was typed on the page, with no frame (<c>/IT /FreeTextTypeWriter</c>).</summary>
    public bool IsTypewritten { get; internal init; }

    /// <summary>Gets the line that ties the text to what it is about; null where the file gives none, or one of neither two points nor three.</summary>
    public PdfCallout? Callout { get; internal init; }
}
