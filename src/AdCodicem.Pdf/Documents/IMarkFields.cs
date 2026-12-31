namespace AdCodicem.Pdf.Documents;

/// <summary>What fills the fields of a mark's texts.</summary>
internal interface IMarkFields
{
    /// <summary>Gives <paramref name="text"/> as page <paramref name="index"/> says it, whose place in a piece <paramref name="piece"/> is.</summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">What the texts of the pages repeat passed the limit.</exception>
    string Fill(PdfStampText text, PdfPageIndex index, PiecePlace piece);

    /// <summary>Gives page <paramref name="index"/> as a drawing that knows it is given it.</summary>
    /// <remarks>An empty label is not reported: what the drawing makes of it is its caller's.</remarks>
    /// <exception cref="Diagnostics.PdfLimitExceededException">What the texts of the pages repeat passed the limit.</exception>
    PdfMarkPage PageOf(PdfPageIndex index);
}
