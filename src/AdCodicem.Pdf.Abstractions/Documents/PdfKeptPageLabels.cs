namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfPageLabelPlan.Keep"/> gives: each page keeps its label.</summary>
public sealed record PdfKeptPageLabels : PdfPageLabelPlan
{
    internal PdfKeptPageLabels()
    {
    }
}
