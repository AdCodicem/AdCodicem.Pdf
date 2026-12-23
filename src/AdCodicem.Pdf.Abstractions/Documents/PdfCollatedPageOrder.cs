namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The order that takes groups of pages of each part in turn (<see cref="PdfPageOrder.Collate"/>). A part that runs out is passed
/// over, the others going on, and the report says that the counts differ (<see cref="PdfOperationCode.PageCountsUneven"/>).
/// </summary>
public sealed record PdfCollatedPageOrder : PdfPageOrder
{
    internal PdfCollatedPageOrder(int groupSize) => GroupSize = groupSize;

    /// <summary>Gets how many pages of a part come before the next part's turn, 1 at least.</summary>
    public int GroupSize { get; }
}
