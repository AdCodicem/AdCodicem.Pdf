namespace AdCodicem.Pdf.Documents;

/// <summary>Why a member of a portfolio stays attached to the volume instead of giving it pages.</summary>
public enum PdfKeptAttachmentReason
{
    /// <summary>It is neither a PDF nor an image of a format the library tells: JPEG, JPEG 2000, PNG or TIFF.</summary>
    NotPdf,

    /// <summary>It is an image, which <see cref="PdfUnpackOptions.ImageMembers"/> keeps attached, or of which no page can be made.</summary>
    Image,

    /// <summary>It is an encrypted PDF.</summary>
    Encrypted,

    /// <summary>It gives no page: its bytes are missing or damaged, an image's headers among them, or its pages cannot be copied.</summary>
    Unreadable,

    /// <summary>It is a portfolio nested deeper than <see cref="PdfUnpackOptions.MaxNestingDepth"/> lets one be unpacked.</summary>
    TooDeep,

    /// <summary>It passed a guard: <see cref="PdfUnpackOptions.MaxMembers"/>, <see cref="PdfUnpackOptions.MaxScratchLength"/>, or one of the reader's limits.</summary>
    PastLimit,
}
