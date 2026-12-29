namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an <see cref="IPdfStamper"/> puts on the pages of an existing document, around what they show already (ADR 74): a stamp
/// (<see cref="PdfStamp"/>). Immutable, and safe to share.
/// </summary>
public closed record PdfMark
{
    private protected PdfMark()
    {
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
}
