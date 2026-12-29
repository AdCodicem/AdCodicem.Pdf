namespace AdCodicem.Pdf.Content;

/// <summary>How much of a page's content its streams gave.</summary>
internal enum PdfContentExtent
{
    /// <summary>All of it.</summary>
    Whole,

    /// <summary>What a damaged stream decodes to before its fault, which is what a viewer shows of it.</summary>
    Damaged,

    /// <summary>A part a guard stopped at, or bytes no filter decoded: what follows, and what a viewer shows, is not known.</summary>
    Cut,
}
