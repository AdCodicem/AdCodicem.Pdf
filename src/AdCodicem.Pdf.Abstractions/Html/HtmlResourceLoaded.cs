using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html;

/// <summary>A resource that came: a case of <see cref="HtmlResourceOutcome"/>.</summary>
public sealed record HtmlResourceLoaded
{
    /// <summary>Says a resource came.</summary>
    /// <param name="length">How many bytes of it were read.</param>
    /// <param name="mediaType">What it was given as; null where whoever held it did not say.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    public HtmlResourceLoaded(long length, PdfMediaType? mediaType = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        (Length, MediaType) = (length, mediaType);
    }

    /// <summary>Gets how many bytes of the resource were read.</summary>
    public long Length { get; }

    /// <summary>Gets what the resource was given as; null where whoever held it did not say.</summary>
    public PdfMediaType? MediaType { get; }
}
