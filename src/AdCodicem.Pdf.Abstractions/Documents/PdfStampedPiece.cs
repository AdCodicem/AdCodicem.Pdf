namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where a piece is once stamped (<see cref="IPdfStamper.Stamp(IPdfDocument, PdfExhibitStamp, IReadOnlyList{PdfPiece})"/>): separator pages,
/// inserted before the pieces, move the pages after them. Compared by what it holds.
/// </summary>
/// <remarks>An edit of the document's pages made after the call moves them again, and this does not follow.</remarks>
public sealed record PdfStampedPiece
{
    internal PdfStampedPiece(PdfPiece piece, PdfPageIndex[] pages, PdfPageIndex? separator) =>
        (Piece, Pages, Separator) = (piece, Array.AsReadOnly(pages), separator);

    /// <summary>Gets the piece, as it was given.</summary>
    public PdfPiece Piece { get; }

    /// <summary>Gets the pages the piece is on now, in the document's order, its separator not among them.</summary>
    public IReadOnlyList<PdfPageIndex> Pages { get; }

    /// <summary>Gets the separator page before the piece's first page: the one inserted, or the one an earlier stamping of the file left there; null for none.</summary>
    public PdfPageIndex? Separator { get; }

    /// <inheritdoc/>
    public bool Equals(PdfStampedPiece? other) =>
        ReferenceEquals(this, other)
        || (other is not null && Piece.Equals(other.Piece) && Separator == other.Separator && Pages.SequenceEqual(other.Pages));

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Piece, Pages[0], Pages.Count, Separator);
}
