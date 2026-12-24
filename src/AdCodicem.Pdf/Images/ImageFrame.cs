namespace AdCodicem.Pdf.Images;

/// <summary>
/// One image of a file, as its container parser read it: what the image's dictionary holds, where its data lies, and what its
/// page's geometry follows.
/// </summary>
internal sealed record ImageFrame
{
    /// <summary>Gets how many columns the file stores.</summary>
    public required int Width { get; init; }

    /// <summary>Gets how many rows the file stores.</summary>
    public required int Height { get; init; }

    /// <summary>Gets the images the frame is drawn from, one at least: a single one but where the file cuts its pictures.</summary>
    public required IReadOnlyList<ImageTile> Tiles { get; init; }

    /// <summary>Gets the name of the filter that decodes the data; null for plain samples.</summary>
    public string? Filter { get; init; }

    /// <summary>Gets the bits of each component; null where the data says it.</summary>
    public int? BitsPerComponent { get; init; }

    /// <summary>Gets the name of the device color space of the components; null where the data says its colors.</summary>
    public string? ColorSpace { get; init; }

    /// <summary>
    /// Gets the colors the samples are numbers of, three bytes each, over <see cref="ColorSpace"/> or <see cref="Profile"/>:
    /// null where the samples are colors themselves.
    /// </summary>
    public byte[]? Palette { get; init; }

    /// <summary>Gets the ICC profile that says what the components are, over <see cref="ColorSpace"/>; null for none.</summary>
    public IccProfile? Profile { get; init; }

    /// <summary>Gets how many bytes of a compressed profile were decoded to read it, whether it is used or not.</summary>
    public long ProfileLength { get; init; }

    /// <summary>Gets the range of the components drawn transparent, as the dictionary writes its <c>/Mask</c>; null for none.</summary>
    public string? ColorKey { get; init; }

    /// <summary>Gets how opaque each pixel is, one component a pixel; null for an image that says no more than its color key.</summary>
    public ImageSoftMask? SoftMask { get; init; }

    /// <summary>Gets the image's <c>/Decode</c> array, as the dictionary writes it; null for the default.</summary>
    public string? Decode { get; init; }

    /// <summary>Gets the image's <c>/SMaskInData</c>: how the data holds its own transparency; 0 for none.</summary>
    public int SoftMaskInData { get; init; }

    /// <summary>Gets the orientation the file states, 1 to 8 as EXIF numbers them; 1 where it states none.</summary>
    public int Orientation { get; init; } = 1;

    /// <summary>Gets the resolution the file states; null for none.</summary>
    public ImageResolution? Resolution { get; init; }

    /// <summary>
    /// Gets how much taller than wide a pixel is, where the file states the pixels' shape without a resolution: 1 for a square.
    /// </summary>
    public double PixelAspect { get; init; } = 1;

    /// <summary>Gets the version of PDF the image needs, ten times its value.</summary>
    public int Version { get; init; } = 14;
}
