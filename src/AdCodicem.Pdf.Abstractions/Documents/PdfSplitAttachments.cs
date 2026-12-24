namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Which parts of a split carry the files attached to the document as a whole: those its embedded files list, and those its
/// catalog associates with it. A file a page holds, associated with it or in one of its annotations, follows its page, whatever the value.
/// </summary>
public enum PdfSplitAttachments
{
    /// <summary>The first part alone. The default.</summary>
    FirstPart,

    /// <summary>Every part, each with its own copy.</summary>
    EveryPart,

    /// <summary>No part.</summary>
    None,
}
