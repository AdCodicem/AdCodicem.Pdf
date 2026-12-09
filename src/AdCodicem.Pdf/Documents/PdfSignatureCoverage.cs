namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Which bytes of the file a signature covers, read from its <c>/ByteRange</c> and its <c>/Contents</c> alone
/// (<see cref="PdfSignatureInfo.Coverage"/>): what it covers, never whether what it covers was signed by anyone — that is a
/// matter of cryptography, which the core leaves to <c>AdCodicem.Pdf.Signing</c>.
/// </summary>
/// <remarks>
/// A byte range is well formed when it is pairs of non-negative integers, ascending, not overlapping, starting at 0 and
/// inside the file, leaving one gap that holds exactly the signature's own <c>/Contents</c> string, from its <c>&lt;</c>
/// to its <c>&gt;</c>, hexadecimal digits alone between them, in a signature dictionary written in the file's own bytes —
/// not in an object stream. A well-formed range that leaves out more, its dictionary's end included, is
/// <see cref="Partial"/>.
/// </remarks>
public enum PdfSignatureCoverage
{
    /// <summary>
    /// The covered bytes end at the end of the file's last revision — just past its <c>%%EOF</c>, line end included or
    /// not —, and nothing follows: the signature covers the whole file but its own <c>/Contents</c>.
    /// </summary>
    WholeFile,

    /// <summary>
    /// The covered bytes end at the end of a revision, and later revisions or other bytes follow: the signature covers that
    /// revision, the one <see cref="PdfSignatureInfo.Revision"/> names, and nothing after it.
    /// </summary>
    WholeRevision,

    /// <summary>
    /// The covered bytes end anywhere but at a revision's end, or leave uncovered other bytes than the signature's own
    /// <c>/Contents</c>: bytes a reader shows that the signature does not cover.
    /// </summary>
    Partial,

    /// <summary>
    /// The byte range or the gap it leaves is not what the specification requires — not pairs of non-negative integers,
    /// overlapping or descending, not starting at 0, past the end of the file, a gap that is not exactly this signature's
    /// <c>/Contents</c> —, or the signature dictionary cannot exclude its own <c>/Contents</c>: held in an object stream, or
    /// written direct where no key leads to it from an object of the file's own — in a field itself written direct —, or where a
    /// key that leads to it is written twice.
    /// </summary>
    Malformed,

    /// <summary>
    /// The signature was never made: names or zeros in its <c>/ByteRange</c>, or a <c>/Contents</c> of zeros — the room a
    /// signing tool reserves before it signs.
    /// </summary>
    Placeholder,

    /// <summary>A usage-rights signature of PDF 1.5 (<c>/Perms /UR</c>) with no byte range at all, which covers no bytes.</summary>
    NotApplicable,

    /// <summary>
    /// The covered bytes cannot be placed against the revisions: the revision history is unreliable — its index rebuilt —, the
    /// end of a revision is unknown, or the signature dictionary runs past what the reader reads of one object
    /// (<see cref="PdfReaderLimits.MaxObjectLength"/>, past the white space and comments before its header).
    /// </summary>
    Undecidable,
}
