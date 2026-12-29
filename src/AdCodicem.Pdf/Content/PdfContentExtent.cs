namespace AdCodicem.Pdf.Content;

/// <summary>How much of a page's content its streams gave.</summary>
internal enum PdfContentExtent
{
    /// <summary>All of it.</summary>
    Whole,

    /// <summary>
    /// All of it, unchecked, or all but its end: the data ends early, before its checksum or before its last block does, where a viewer
    /// draws what there is and goes on; or it was read despite a fault in its form, without a zlib header or with a predictor's row wrong.
    /// </summary>
    Doubtful,

    /// <summary>
    /// What a damaged stream decodes to: what comes before its fault, nothing where its first byte is lost, or all of it where its
    /// checksum disagrees, restored by the library or not. A viewer stops at the damage, or in what it reads as garbage from there on.
    /// </summary>
    Damaged,

    /// <summary>A part a guard stopped at, or data of a filter the library does not decode: what follows, and what a viewer shows, is not known.</summary>
    Cut,
}
