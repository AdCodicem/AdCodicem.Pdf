namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfPageLabelPlan.Explicit"/> gives: the ranges of the caller.</summary>
public sealed record PdfExplicitPageLabels : PdfPageLabelPlan
{
    internal PdfExplicitPageLabels(PdfPageLabels labels) => Labels = labels;

    /// <summary>Gets the ranges, by the pages of the document written.</summary>
    public PdfPageLabels Labels { get; }
}
