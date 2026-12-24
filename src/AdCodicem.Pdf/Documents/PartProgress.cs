namespace AdCodicem.Pdf.Documents;

/// <summary>Reports the write of one part of a split as a share of the whole: its pages after those written before it.</summary>
/// <param name="progress">Where the split reports.</param>
/// <param name="total">The pages of every part.</param>
internal sealed class PartProgress(IProgress<PdfProgress> progress, long total) : IProgress<PdfProgress>
{
    /// <summary>Gets or sets the pages of the parts written already.</summary>
    public long Before { get; set; }

    /// <inheritdoc/>
    public void Report(PdfProgress value) => progress.Report(value with { Completed = Before + value.Completed, Total = total });
}
