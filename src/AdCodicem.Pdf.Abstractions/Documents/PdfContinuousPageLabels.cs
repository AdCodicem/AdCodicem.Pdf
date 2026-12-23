namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfPageLabelPlan.Continuous"/> gives: one decimal run across the document.</summary>
public sealed record PdfContinuousPageLabels : PdfPageLabelPlan
{
    internal PdfContinuousPageLabels()
    {
    }
}
