namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The order of a two-sided document scanned one side at a time (<see cref="PdfPageOrder.Duplex"/>): the fronts, the first of two
/// parts, each followed by its back, from the second. Where one part has more pages, they come last, and the report says so
/// (<see cref="PdfOperationCode.PageCountsUneven"/>).
/// </summary>
public sealed record PdfDuplexPageOrder : PdfPageOrder
{
    internal PdfDuplexPageOrder(bool reverseBacks) => ReverseBacks = reverseBacks;

    /// <summary>Gets a value indicating whether the backs are taken from the last to the first.</summary>
    public bool ReverseBacks { get; }
}
