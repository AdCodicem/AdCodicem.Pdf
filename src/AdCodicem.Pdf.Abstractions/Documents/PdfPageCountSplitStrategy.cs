namespace AdCodicem.Pdf.Documents;

/// <summary>The strategy that starts a part every so many pages (<see cref="PdfSplitStrategy.ByPageCount"/>).</summary>
public sealed record PdfPageCountSplitStrategy : PdfSplitStrategy
{
    internal PdfPageCountSplitStrategy(int pagesPerPart) => PagesPerPart = pagesPerPart;

    /// <summary>Gets how many pages each part has, 1 at least; the last part may have fewer.</summary>
    public int PagesPerPart { get; }
}
