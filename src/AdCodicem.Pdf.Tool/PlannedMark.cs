using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>A mark <c>adpdf stamp</c> puts, from its options or from a plan: one of the kinds a plan names.</summary>
/// <param name="Mark">What every kind of mark says.</param>
/// <param name="Kind">The kind's name, in a plan and in the JSON.</param>
/// <param name="Pages">The pages it goes on.</param>
/// <param name="SkipsFirstPage">Whether the document's first page is left out of them.</param>
internal closed record PlannedMark(PdfMark Mark, string Kind, PdfPageSelection Pages, bool SkipsFirstPage)
{
    /// <summary>Puts the mark on <paramref name="document"/> through <paramref name="stamper"/>.</summary>
    public abstract void PutOn(IPdfDocument document, IPdfStamper stamper);
}

/// <summary>A stamp.</summary>
/// <param name="Stamp">The stamp.</param>
internal sealed record PlannedStamp(PdfStamp Stamp) : PlannedMark(Stamp, "stamp", Stamp.Pages, false)
{
    /// <inheritdoc/>
    public override void PutOn(IPdfDocument document, IPdfStamper stamper) => stamper.Stamp(document, Stamp);
}

/// <summary>A header, a footer or both.</summary>
/// <param name="HeaderFooter">The two.</param>
internal sealed record PlannedHeaderFooter(PdfHeaderFooter HeaderFooter)
    : PlannedMark(HeaderFooter, "headerFooter", HeaderFooter.Pages, HeaderFooter.SkipFirstPage)
{
    /// <inheritdoc/>
    public override void PutOn(IPdfDocument document, IPdfStamper stamper) => stamper.Stamp(document, HeaderFooter);
}
