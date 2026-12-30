namespace AdCodicem.Pdf.Documents;

/// <summary>What a page a call marked is to the pieces of a case file.</summary>
internal closed record PiecePlace
{
    /// <summary>Gets what a page is to a mark that names no piece.</summary>
    public static PiecePlace None { get; } = new Unnamed();

    /// <summary>What a page is to a mark that names no piece: a stamp, a header, a number.</summary>
    internal sealed record Unnamed : PiecePlace;

    /// <summary>What a page is to the piece an exhibit stamp names.</summary>
    /// <param name="Piece">The piece.</param>
    /// <param name="Count">How many pages it has, its separator not among them.</param>
    internal closed record OfPiece(PdfPiece Piece, int Count) : PiecePlace;

    /// <summary>A page of the piece.</summary>
    /// <param name="Piece">The piece.</param>
    /// <param name="Count">How many pages it has.</param>
    /// <param name="Place">The page's place in it, from 1.</param>
    internal sealed record Page(PdfPiece Piece, int Count, int Place) : OfPiece(Piece, Count);

    /// <summary>The separator before it, which has no place in it.</summary>
    /// <param name="Piece">The piece.</param>
    /// <param name="Count">How many pages it has.</param>
    internal sealed record Separator(PdfPiece Piece, int Count) : OfPiece(Piece, Count);
}
