namespace AdCodicem.Pdf.Diagnostics;

/// <summary>Why an image file cannot become a page (<see cref="PdfImageException"/>).</summary>
public enum PdfImageFault
{
    /// <summary>The file is of no format the library makes a page of, by its first bytes.</summary>
    UnknownFormat = 0,

    /// <summary>The file is of a format the library reads, and uses a feature of it that PDF cannot hold without decoding the image.</summary>
    Unsupported,

    /// <summary>The file's headers are damaged, or end before the image's data starts.</summary>
    Damaged,

    /// <summary>
    /// The image must be encoded otherwise, without loss, to be held by a page, which the caller refused
    /// (<see cref="Documents.PdfImagePageOptions.AllowLosslessRewrites"/>).
    /// </summary>
    RewriteRefused,
}
