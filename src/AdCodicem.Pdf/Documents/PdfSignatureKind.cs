namespace AdCodicem.Pdf.Documents;

/// <summary>What a signature of a document is for (<see cref="PdfSignatureInfo.Kind"/>).</summary>
public enum PdfSignatureKind
{
    /// <summary>
    /// An approval signature: a signature field's value that neither <c>/Perms</c> names nor is a document time stamp
    /// (ISO 32000-2, 12.8.1).
    /// </summary>
    Approval,

    /// <summary>
    /// A certification: the signature <c>/Perms /DocMDP</c> names, which says what may change after it (ISO 32000-2, 12.8.2.2).
    /// </summary>
    Certification,

    /// <summary>
    /// A document time stamp: a signature dictionary of type <c>/DocTimeStamp</c>, or whose subfilter is
    /// <c>/ETSI.RFC3161</c> (ISO 32000-2, 12.8.5).
    /// </summary>
    DocumentTimestamp,

    /// <summary>
    /// A usage-rights signature: the one <c>/Perms /UR3</c> names, or <c>/UR</c> in a file written for PDF 1.5
    /// (ISO 32000-1, 12.8.2.3).
    /// </summary>
    UsageRights,
}
