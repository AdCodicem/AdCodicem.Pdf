namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The standard a generated document is written to hold to. Internal until M13, which writes the metadata and the output intent a
/// claim needs (ADR 72): what a target changes in the fonts is ready, and tested, before.
/// </summary>
internal enum ConformanceTarget
{
    /// <summary>None.</summary>
    None,

    /// <summary>PDF/A-1b, ISO 19005-1.</summary>
    PdfA1b,

    /// <summary>PDF/A-2u, ISO 19005-2.</summary>
    PdfA2u,

    /// <summary>PDF/A-3u, ISO 19005-3.</summary>
    PdfA3u,

    /// <summary>PDF/A-4, ISO 19005-4.</summary>
    PdfA4,

    /// <summary>PDF/UA-1, ISO 14289-1.</summary>
    PdfUA1,
}
