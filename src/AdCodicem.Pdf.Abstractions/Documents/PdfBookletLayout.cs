namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The layout of a saddle-stitched booklet (<see cref="PdfImpositionLayout.Booklet"/>): two pages a side, the last beside the first,
/// so that the sheets, printed on both sides, read in order once folded together.
/// </summary>
/// <remarks>
/// Two sheets of the document written are the front and the back of one of paper, turned over its short edge. Blank pages after the last make the count a multiple of
/// four, and are reported (<see cref="PdfOperationCode.BookletPadded"/>).
/// </remarks>
public sealed record PdfBookletLayout : PdfImpositionLayout
{
    internal PdfBookletLayout()
    {
    }
}
