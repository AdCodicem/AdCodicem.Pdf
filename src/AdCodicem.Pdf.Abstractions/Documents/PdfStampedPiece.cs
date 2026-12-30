namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where a piece is once stamped (<see cref="IPdfStamper.Stamp(IPdfDocument, PdfExhibitStamp, IReadOnlyList{PdfPiece})"/>): separator pages,
/// inserted before the pieces, move the pages after them. Compared by what it holds.
/// </summary>
/// <remarks>An edit of the document's pages made after the call moves them again, and this does not follow.</remarks>
public sealed record PdfStampedPiece
{
    /// <summary>Says where <paramref name="piece"/> is, as a stamping does: what stands in for <see cref="IPdfStamper"/> in a test gives one.</summary>
    /// <param name="piece">The piece, as it was given.</param>
    /// <param name="pages">The pages it is on, at least one, each once and in the document's order; copied.</param>
    /// <param name="separator">The separator page before its first page, not one of <paramref name="pages"/>; none unless it is given.</param>
    /// <exception cref="ArgumentNullException"><paramref name="piece"/> or <paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="pages"/> is empty, or not in ascending order without a repeat, or holds <paramref name="separator"/>.</exception>
    public PdfStampedPiece(PdfPiece piece, IReadOnlyList<PdfPageIndex> pages, PdfPageIndex? separator = null)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(pages);
        PdfPageIndex[] own = [.. pages];

        if (own.Length == 0)
        {
            throw new ArgumentException("A piece is on one page at least.", nameof(pages));
        }

        for (var i = 1; i < own.Length; i++)
        {
            if (own[i] <= own[i - 1])
            {
                throw new ArgumentException("A piece's pages are given once each, in the document's order.", nameof(pages));
            }
        }

        if (separator is { } before && own.Contains(before))
        {
            throw new ArgumentException("A piece's separator is not one of its pages.", nameof(separator));
        }

        (Piece, Pages, Separator) = (piece, Array.AsReadOnly(own), separator);
    }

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
