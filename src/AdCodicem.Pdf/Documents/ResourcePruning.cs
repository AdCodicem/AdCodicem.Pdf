namespace AdCodicem.Pdf.Documents;

/// <summary>Which parts of a document written are copied without the resources their pages do not use.</summary>
internal enum ResourcePruning
{
    /// <summary>None: every page keeps the resources it was given.</summary>
    None,

    /// <summary>The parts that take some of their document's pages; one that takes them all is copied as it is.</summary>
    Partial,

    /// <summary>Every part: an extraction, whatever pages it takes.</summary>
    Every,
}
