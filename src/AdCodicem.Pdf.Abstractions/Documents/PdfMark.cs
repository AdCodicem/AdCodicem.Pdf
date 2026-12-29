using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an <see cref="IPdfStamper"/> puts on the pages of an existing document, around what they show already (ADR 74): a stamp
/// (<see cref="PdfStamp"/>), a header and a footer (<see cref="PdfHeaderFooter"/>), the stamp of a case file's pieces
/// (<see cref="PdfExhibitStamp"/>), or Bates numbers (<see cref="PdfBatesNumbering"/>). Immutable, and safe to share.
/// </summary>
public closed record PdfMark
{
    private protected PdfMark(PdfMarkId id) => Id = id;

    /// <summary>
    /// Gets what the mark is known by in the document. Each kind of mark has one of its own by default; two marks put on one page
    /// before a save each have theirs, or the second is refused.
    /// </summary>
    /// <exception cref="ArgumentException">The value is its type's default, which identifies nothing.</exception>
    public PdfMarkId Id
    {
        get;
        init => field = string.IsNullOrEmpty(value.Value)
            ? throw new ArgumentException("The value identifies no mark.", nameof(Id))
            : value;
    }

    /// <summary>Gets whether the mark is drawn over what the page shows, the default, or under it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfMarkDepth"/>'s.</exception>
    public PdfMarkDepth Depth
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Depth), value, "The value is not a depth.");
    }

    /// <summary>
    /// Gets how much the mark hides of what is behind it, taken as one object: where its own parts overlap, none shows through
    /// another. <see cref="PdfOpacity.Opaque"/> by default; any other needs PDF 1.4, which the save raises the document to.
    /// </summary>
    public PdfOpacity Opacity { get; init; } = PdfOpacity.Opaque;
}
