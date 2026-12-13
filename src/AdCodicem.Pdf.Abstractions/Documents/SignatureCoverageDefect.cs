namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Why a signature's coverage is not a whole revision (<c>SignatureCoverage</c>, in <c>AdCodicem.Pdf</c>): what the <c>signature.*</c> rules
/// report of it (M04 slice 8).
/// </summary>
internal enum SignatureCoverageDefect : byte
{
    /// <summary>None: the coverage is a revision whole, undecidable, a placeholder or not applicable.</summary>
    None,

    /// <summary>
    /// The <c>/ByteRange</c> is absent or not what ISO 32000 requires: not pairs of non-negative integers, two pairs or more,
    /// starting at 0, ascending, not overlapping and inside the file.
    /// </summary>
    RangeMalformed,

    /// <summary>The signature dictionary lies in an object stream, where no byte range can leave out its <c>/Contents</c>.</summary>
    InObjectStream,

    /// <summary>The signature dictionary is written direct where no key leads to it: it has no bytes of its own to leave out.</summary>
    WrittenApart,

    /// <summary>
    /// The bytes the range leaves out are not exactly the signature's <c>/Contents</c>: no gap is the string, or the string is
    /// not one of hexadecimal digits that a gap could hold.
    /// </summary>
    GapNotContents,

    /// <summary>The range leaves out bytes beside the signature's own <c>/Contents</c>: another gap, or its dictionary's end.</summary>
    BytesLeftOut,

    /// <summary>The covered bytes end inside a revision, or before it, at no revision's end.</summary>
    EndsInsideRevision,
}
