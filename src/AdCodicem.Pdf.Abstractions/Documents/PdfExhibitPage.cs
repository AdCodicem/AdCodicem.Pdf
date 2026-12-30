namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The page an exhibit stamp's drawing lies on, given to a <see cref="PdfExhibitDrawing"/>: as the document has it once its edits are made, and its place in its
/// piece as it was stamped, whatever pages went since. Immutable, and compared by what it holds.
/// </summary>
public sealed record PdfExhibitPage
{
    /// <summary>Says which page a drawing lies on, as a save does: a test of a drawing gives one.</summary>
    /// <param name="number">The page's number in the document, from 1.</param>
    /// <param name="count">How many pages the document has.</param>
    /// <param name="label">The page's label; empty where it is.</param>
    /// <param name="piece">The piece the page is of.</param>
    /// <param name="piecePage">The page's place in the piece, from 1.</param>
    /// <param name="piecePages">How many pages the piece has.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="number"/> is under 1, or over <paramref name="count"/>; or <paramref name="piecePage"/> is under 1, or over <paramref name="piecePages"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> or <paramref name="piece"/> is null.</exception>
    public PdfExhibitPage(int number, int count, string label, PdfPiece piece, int piecePage, int piecePages)
    {
        PdfMarkPage.CheckPlace(number, count, nameof(number));
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(piece);
        PdfMarkPage.CheckPlace(piecePage, piecePages, nameof(piecePage));
        (Number, Count, Label, Piece, PiecePage, PiecePages) = (number, count, label, piece, piecePage, piecePages);
    }

    /// <summary>Gets the page's number in the document, from 1: what <c>{page}</c> says in a text.</summary>
    public int Number { get; }

    /// <summary>Gets how many pages the document has: what <c>{pages}</c> says.</summary>
    public int Count { get; }

    /// <summary>Gets the page's label, as viewers show it: what <c>{label}</c> says; its number where the document labels none, and empty where its label is.</summary>
    public string Label { get; }

    /// <summary>Gets the piece the page is of, as it was given to the stamper: its <see cref="PdfPiece.Number"/> is what <c>{piece}</c> says.</summary>
    public PdfPiece Piece { get; }

    /// <summary>Gets the page's place in the piece, from 1, as it was stamped: what <c>{piece-page}</c> says.</summary>
    public int PiecePage { get; }

    /// <summary>Gets how many pages the piece had as it was stamped, its separator not among them: what <c>{piece-pages}</c> says.</summary>
    public int PiecePages { get; }
}
