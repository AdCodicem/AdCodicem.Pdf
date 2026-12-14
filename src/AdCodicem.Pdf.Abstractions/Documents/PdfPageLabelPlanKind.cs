namespace AdCodicem.Pdf.Documents;

/// <summary>Which labels a document made of parts gives its pages (<see cref="PdfPageLabelPlan"/>).</summary>
public enum PdfPageLabelPlanKind
{
    /// <summary>Each page keeps the label its document gave it (<see cref="PdfPageLabelPlan.Keep"/>).</summary>
    Keep = 0,

    /// <summary>One decimal run across the document, from 1 (<see cref="PdfPageLabelPlan.Continuous"/>).</summary>
    Continuous,

    /// <summary>Each part numbered from 1, behind its own prefix (<see cref="PdfPageLabelPlan.PerPart"/>).</summary>
    PerPart,

    /// <summary>The ranges the caller gives (<see cref="PdfPageLabelPlan.Explicit"/>).</summary>
    Explicit,
}
