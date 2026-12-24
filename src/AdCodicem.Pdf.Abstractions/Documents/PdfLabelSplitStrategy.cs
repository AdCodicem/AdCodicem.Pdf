namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The strategy that starts a part wherever the style or the prefix of the page labels changes
/// (<see cref="PdfSplitStrategy.ByLabels"/>): a preface numbered <c>i</c>, <c>ii</c>, then a body numbered <c>1</c>, <c>2</c>,
/// make two parts.
/// </summary>
/// <remarks>
/// Labels that start again from 1 in the same style and with the same prefix start no part. A document without labels, or whose
/// labels never change, makes one part, which the plan reports (<see cref="PdfOperationCode.SplitBoundaryMissing"/>).
/// </remarks>
public sealed record PdfLabelSplitStrategy : PdfSplitStrategy
{
    internal static readonly PdfLabelSplitStrategy Instance = new();

    private PdfLabelSplitStrategy()
    {
    }
}
