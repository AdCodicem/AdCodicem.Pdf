using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html;

/// <summary>A resource that came: a case of <see cref="HtmlResourceOutcome"/>.</summary>
public sealed record HtmlResourceLoaded
{
    /// <summary>Says a resource came.</summary>
    /// <param name="length">How many bytes of it were read.</param>
    /// <param name="mediaType">What it was given as; null where whoever held it did not say.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="mediaType"/> is the default value, which is no type.</exception>
    public HtmlResourceLoaded(long length, PdfMediaType? mediaType = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        Length = length;
        MediaType = mediaType is not { Value.Length: 0 } ? mediaType : throw new ArgumentException("The value is the default one, which is no media type.", nameof(mediaType));
    }

    /// <summary>Gets how many bytes of the resource were read.</summary>
    public long Length { get; }

    /// <summary>Gets what the resource was given as; null where whoever held it did not say.</summary>
    public PdfMediaType? MediaType { get; }
}
