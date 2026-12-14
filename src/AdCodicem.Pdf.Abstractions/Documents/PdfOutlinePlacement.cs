namespace AdCodicem.Pdf.Documents;

/// <summary>Where a part's outline goes in a document made of parts (<see cref="PdfAssemblyPartOptions.Outline"/>).</summary>
public enum PdfOutlinePlacement
{
    /// <summary>The part's top-level items stay at the top level of the document's outline.</summary>
    Keep,

    /// <summary>
    /// The part's items go under a new top-level item carrying the part's title and leading to its first page: the case-file
    /// default.
    /// </summary>
    Nest,

    /// <summary>The part's outline is left out, as the caller asked.</summary>
    Drop,
}
