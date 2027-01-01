namespace AdCodicem.Pdf.Documents;

/// <summary>How an image file becomes pages: immutable, and safe to share.</summary>
public sealed record PdfImagePageOptions
{
    /// <summary>The least resolution an image is taken at, in dots per inch.</summary>
    internal const double LeastResolution = 10;

    /// <summary>The greatest resolution an image is taken at, in dots per inch.</summary>
    internal const double GreatestResolution = 20_000;

    /// <summary>Gets the options an image takes when none are given.</summary>
    public static PdfImagePageOptions Default { get; } = new();

    /// <summary>Gets the page's size; <see cref="PdfImagePageSize.TrueSizeUpToA4"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfImagePageSize PageSize
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(PageSize));
            field = value;
        }
    } = PdfImagePageSize.TrueSizeUpToA4;

    /// <summary>Gets which way up the image is drawn; <see cref="PdfImageOrientation.Exif"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfImageOrientation"/>'s.</exception>
    public PdfImageOrientation Orientation
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "The value is not an image orientation.");
    }

    /// <summary>
    /// Gets the resolution, in dots per inch, of an image whose file states none, or one that is zero, below 10 or above
    /// 20,000; 96 by default. Its use is reported (<see cref="PdfOperationCode.ImageResolutionAssumed"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 10 to 20,000.</exception>
    public PdfResolution FallbackResolution
    {
        get;
        init => field = value.Value is >= LeastResolution and <= GreatestResolution
            ? value
            : throw new ArgumentOutOfRangeException(nameof(FallbackResolution), value, "A resolution is from 10 to 20,000 dots per inch.");
    } = (PdfResolution)96;

    /// <summary>
    /// Gets a value indicating whether an image PDF cannot hold as its file encodes it may be encoded otherwise, without loss,
    /// each rewrite reported; true by default. When false, such an image is refused
    /// (<see cref="Diagnostics.PdfImageFault.RewriteRefused"/>). A JPEG or JPEG 2000 file never needs it: its data is always the
    /// file's. A TIFF file does where its samples are not compressed, or are of 16 bits with the least significant byte first:
    /// they are compressed with Flate; where its bytes have their bits in the reverse order; where its JPEG strips share their
    /// tables; and where its PackBits data holds bytes that do nothing. A PNG file does where it is interlaced, or has an opacity
    /// for each pixel, or colors of its palette partly transparent.
    /// </summary>
    public bool AllowLosslessRewrites { get; init; } = true;

    /// <summary>Gets what becomes of the file's metadata; <see cref="PdfImageMetadataPolicy.Keep"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfImageMetadataPolicy"/>'s.</exception>
    public PdfImageMetadataPolicy Metadata
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Metadata), value, "The value is not an image metadata policy.");
    }

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfImagePageOptionsBuilder CreateBuilder() => new(new PdfImagePageOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfImagePageOptionsBuilder ToBuilder() => new(this);
}
