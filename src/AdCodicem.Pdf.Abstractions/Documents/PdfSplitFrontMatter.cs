namespace AdCodicem.Pdf.Documents;

/// <summary>Where a split by bookmark puts the pages before the first bookmark: a cover, a table of contents.</summary>
public enum PdfSplitFrontMatter
{
    /// <summary>In a part of their own, the first, which no bookmark opens. The default.</summary>
    OwnPart,

    /// <summary>In the part the first bookmark opens, before its own pages.</summary>
    FirstPart,
}
