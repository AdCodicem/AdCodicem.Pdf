namespace AdCodicem.Pdf.Documents;

/// <summary>How the page made of an image takes its size (<see cref="PdfImagePageSize"/>).</summary>
public enum PdfImagePageSizeKind
{
    /// <summary>The image's true size, scaled down to an A4 sheet where it is larger (<see cref="PdfImagePageSize.TrueSizeUpToA4"/>).</summary>
    TrueSizeUpToA4 = 0,

    /// <summary>The image's true size, whatever it is (<see cref="PdfImagePageSize.TrueSize"/>).</summary>
    TrueSize,

    /// <summary>A box the caller gives, the image scaled to it (<see cref="PdfImagePageSize.Fit"/>).</summary>
    Fit,
}
