namespace AdCodicem.Pdf.Annotations;

/// <summary>A rubber stamp, as the file has it: one this library writes as an annotation too.</summary>
public sealed record PdfStampAnnotation : PdfMarkupAnnotation
{
    internal PdfStampAnnotation()
    {
    }

    /// <summary>Gets what the stamp says it is; <see cref="PdfStampName.Draft"/> where the file does not say.</summary>
    public PdfStampName StampName { get; internal init; } = PdfStampName.Draft;
}
