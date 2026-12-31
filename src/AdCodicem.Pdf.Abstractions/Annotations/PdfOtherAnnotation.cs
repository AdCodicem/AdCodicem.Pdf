namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation of a kind this library reads no more of than what every annotation has: a sound, a film, one <see cref="PdfAnnotation.Subtype"/> names that no standard does.</summary>
public sealed record PdfOtherAnnotation : PdfAnnotation
{
    internal PdfOtherAnnotation()
    {
    }
}
