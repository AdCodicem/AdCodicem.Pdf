namespace AdCodicem.Pdf.Documents;

/// <summary>The view of a page fitted to the window, made with <see cref="PdfOpenView.Fitted"/>: <c>view=Fit</c> or <c>view=FitH,72</c>.</summary>
public sealed record PdfFitView : PdfOpenView
{
    internal PdfFitView(PdfDestinationFit fit, double? position) => (Fit, Position) = (fit, position);

    /// <summary>Gets how the page is fitted: any fit but <see cref="PdfDestinationFit.XYZ"/> and <see cref="PdfDestinationFit.FitR"/>.</summary>
    public PdfDestinationFit Fit { get; }

    /// <summary>Gets the distance from the page's top edge, or from its left edge for a fit of its height, that is shown first; null for the edge.</summary>
    public double? Position { get; }

    /// <summary>Tells whether <paramref name="fit"/> is one of this view's.</summary>
    internal static bool Takes(PdfDestinationFit fit) => fit.Value is "Fit" or "FitB" || HasPosition(fit);

    /// <summary>Tells whether <paramref name="fit"/> takes a position.</summary>
    internal static bool HasPosition(PdfDestinationFit fit) => fit.Value is "FitH" or "FitBH" or "FitV" or "FitBV";
}
