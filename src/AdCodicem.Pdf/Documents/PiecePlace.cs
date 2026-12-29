namespace AdCodicem.Pdf.Documents;

/// <summary>What a page a call marked is to a piece of a case file.</summary>
/// <param name="Piece">The piece.</param>
/// <param name="Count">How many pages it has, its separator not among them.</param>
internal closed record PiecePlace(PdfPiece Piece, int Count)
{
    /// <summary>A page of the piece.</summary>
    /// <param name="Piece">The piece.</param>
    /// <param name="Count">How many pages it has.</param>
    /// <param name="Place">The page's place in it, from 1.</param>
    internal sealed record Page(PdfPiece Piece, int Count, int Place) : PiecePlace(Piece, Count);

    /// <summary>The separator before it, which has no place in it.</summary>
    /// <param name="Piece">The piece.</param>
    /// <param name="Count">How many pages it has.</param>
    internal sealed record Separator(PdfPiece Piece, int Count) : PiecePlace(Piece, Count);
}
