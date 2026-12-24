namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The strategy that puts in each part as many pages, in order, as a file of so many bytes holds
/// (<see cref="PdfSplitStrategy.BySize"/>): a portal that takes files of 10 MB at most is given parts of that size.
/// </summary>
/// <remarks>
/// <para>
/// The analysis writes each part to measure it, and keeps nothing of what it writes: no part of the plan is longer than
/// <see cref="MaxPartLength"/> once written under the same options. A part may be shorter than it could be, as what the pages add
/// to one another is estimated before it is measured, and as a link to another part
/// (<see cref="PdfCrossPartLinks.Remote"/>) counts with the longest name that part's file may have: which part it is, and its
/// name, is not known yet.
/// </para>
/// <para>
/// What pages of two parts share — a font, an image, a form's resources — is in both. A page that is longer than the bound by
/// itself makes a part of its own, longer than the bound, which the plan reports (<see cref="PdfOperationCode.SplitPageOverSize"/>).
/// A page object the document lists again starts
/// another part. The same document and options give the same parts.
/// </para>
/// </remarks>
public sealed record PdfSizeSplitStrategy : PdfSplitStrategy
{
    internal PdfSizeSplitStrategy(long maxPartLength) => MaxPartLength = maxPartLength;

    /// <summary>Gets how many bytes each part's file has at most, 1 at least.</summary>
    public long MaxPartLength { get; }
}
