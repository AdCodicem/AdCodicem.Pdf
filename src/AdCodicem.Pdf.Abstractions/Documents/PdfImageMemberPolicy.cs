namespace AdCodicem.Pdf.Documents;

/// <summary>What an unpacking does with a member that is an image.</summary>
public enum PdfImageMemberPolicy
{
    /// <summary>The image stays attached to the volume. The default.</summary>
    KeepAttached,

    /// <summary>
    /// The image is made a page of the volume, or a page for each frame of a TIFF file, as
    /// <see cref="PdfAssemblyPart.FromImage(Func{Stream}, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does with
    /// <see cref="PdfImagePageOptions.Default"/>. One of a format no page is made of, or that uses a feature PDF cannot hold,
    /// stays attached, as does one whose headers are damaged; each is reported. A TIFF file some of whose frames do not read
    /// gives the pages of the others, and what is lost is reported (<see cref="PdfOperationCode.ImageDataTruncated"/>).
    /// </summary>
    MakePages,
}
