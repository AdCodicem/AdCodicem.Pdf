namespace AdCodicem.Pdf.Images;

/// <summary>What opening an image file costs, a file it refuses included: added to as the file is read.</summary>
internal sealed class ImageCost
{
    /// <summary>Gets or sets how many bytes were decoded, or read of the file again.</summary>
    public long Read { get; set; }

    /// <summary>
    /// Gets or sets how many bytes of the file the pages take past its length, whatever their data becomes: pieces of it that lie
    /// over one another, which a save writes as many times.
    /// </summary>
    public long Again { get; set; }
}
