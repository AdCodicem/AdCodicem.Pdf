namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Which page labels a document made of parts gives its pages (M06, *Page labels*): each page's own, one run across the
/// document, a run for each part, or ranges the caller gives. Whichever it is, the labels are written as the fewest ranges
/// that give them, with a range at page 0.
/// </summary>
public sealed class PdfPageLabelPlan
{
    private PdfPageLabelPlan(PdfPageLabelPlanKind kind, PdfPageLabels? labels)
    {
        Kind = kind;
        Labels = labels;
    }

    /// <summary>
    /// Gets the plan that keeps each page's label: the one its document gave it, or, in a part whose document has no labels,
    /// its number in the document written, from 1 — what a viewer shows it without labels. Where no part has labels, none
    /// are written. The default.
    /// </summary>
    public static PdfPageLabelPlan Keep { get; } = new(PdfPageLabelPlanKind.Keep, null);

    /// <summary>Gets the plan that numbers the document's pages in one decimal run, from 1, whatever their parts' labels.</summary>
    public static PdfPageLabelPlan Continuous { get; } = new(PdfPageLabelPlanKind.Continuous, null);

    /// <summary>
    /// Gets the plan that numbers each part's pages in decimal from 1, behind the part's prefix — none where the part gives
    /// none —, whatever their documents' labels.
    /// </summary>
    public static PdfPageLabelPlan PerPart { get; } = new(PdfPageLabelPlanKind.PerPart, null);

    /// <summary>Gets which plan this is.</summary>
    public PdfPageLabelPlanKind Kind { get; }

    /// <summary>Gets the ranges of an <see cref="Explicit"/> plan, by the pages of the document written; null for the others.</summary>
    public PdfPageLabels? Labels { get; }

    /// <summary>
    /// Gives the plan that labels the document written with <paramref name="labels"/>, whose ranges count pages from the
    /// first of the document written: the pages before the first range get an empty label, and a range starting past the
    /// last page is refused when the document is written. <see cref="PdfPageLabels.None"/>, which has no range, writes no
    /// labels.
    /// </summary>
    /// <param name="labels">The ranges.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="labels"/> is null.</exception>
    public static PdfPageLabelPlan Explicit(PdfPageLabels labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return new PdfPageLabelPlan(PdfPageLabelPlanKind.Explicit, labels);
    }
}
