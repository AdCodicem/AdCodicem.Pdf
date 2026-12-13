namespace AdCodicem.Pdf.Documents;

/// <summary>Why the changes after a signature were not classified (<see cref="PdfSignatureChanges.NotAnalyzedReason"/>).</summary>
public enum PdfNotAnalyzedReason
{
    /// <summary>
    /// The document is encrypted: its strings and streams are ciphertext, whose random initialization vectors make two
    /// encryptions of the same value differ, and decryption is M16's.
    /// </summary>
    Encrypted,

    /// <summary>
    /// The revision history is not reliable (<see cref="IPdfRevisionHistory.IsReliable"/>): the index was rebuilt, or the chain
    /// of cross-reference sections broken, and which revision the signature closes is a guess.
    /// </summary>
    UnreliableHistory,

    /// <summary>
    /// The signature's coverage is undecidable (<see cref="PdfSignatureCoverage.Undecidable"/>): the end of the revision its
    /// bytes reach is unknown.
    /// </summary>
    UndecidableCoverage,

    /// <summary>
    /// The signature closes no revision (<see cref="PdfSignatureInfo.Revision"/> is null): its coverage is partial, malformed,
    /// a placeholder or not applicable, and no signed revision is there to compare the later ones with.
    /// </summary>
    NoRevisionClosed,
}
