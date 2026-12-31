using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How an address's open parameters show the page they open (<see cref="PdfOpenParameters.View"/>): magnified
/// (<see cref="PdfZoomView"/>), fitted to the window (<see cref="PdfFitView"/>), or one rectangle of it
/// (<see cref="PdfRectangleView"/>). Immutable, and safe to share.
/// </summary>
/// <remarks>
/// <para>
/// Distances are in points, measured right and down from the upper left corner of the page as it is shown (RFC 8118,
/// section 3), where a <see cref="PdfDestination"/> counts in the page's user space, up from its lower left corner.
/// </para>
/// <para>
/// Viewers differ. pdf.js takes the distances of <c>zoom</c> for a destination's, up from the lower left corner, and does
/// not read <c>viewrect</c>; a browser built on Chromium reads <c>zoom</c> as this type writes it. The page alone is what every
/// viewer opens alike.
/// </para>
/// </remarks>
public closed record PdfOpenView
{
    /// <summary>Gives the view of the page magnified by <paramref name="zoom"/>.</summary>
    /// <param name="zoom">The magnification, 1 for 100 %.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ValueObjectException"><paramref name="zoom"/> is not a finite number above 0.</exception>
    public static PdfZoomView Magnified(double zoom) => new(PdfMagnification.Create(zoom));

    /// <summary>Gives the view of the page magnified by <paramref name="zoom"/>, a point of it at the window's upper left corner.</summary>
    /// <param name="zoom">The magnification, 1 for 100 %.</param>
    /// <param name="left">The point's distance from the page's left edge.</param>
    /// <param name="top">The point's distance from the page's top edge.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ValueObjectException"><paramref name="zoom"/> is not a finite number above 0.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A distance is not finite.</exception>
    public static PdfZoomView Magnified(double zoom, double left, double top) =>
        new(PdfMagnification.Create(zoom), (Finite(left, nameof(left)), Finite(top, nameof(top))));

    /// <summary>Gives the view of the page fitted to the window.</summary>
    /// <param name="fit">How: <c>Fit</c>, <c>FitB</c>, <c>FitH</c>, <c>FitBH</c>, <c>FitV</c> or <c>FitBV</c>.</param>
    /// <param name="position">
    /// The distance from the page's top edge that <c>FitH</c> and <c>FitBH</c> show first, or from its left edge for <c>FitV</c>
    /// and <c>FitBV</c>; null for the page's edge.
    /// </param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentException"><paramref name="fit"/> is none of these, or takes no position and one is given.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not finite.</exception>
    public static PdfFitView Fitted(PdfDestinationFit fit, double? position = null)
    {
        if (!PdfFitView.Takes(fit))
        {
            throw new ArgumentException("The fit is Fit, FitB, FitH, FitBH, FitV or FitBV.", nameof(fit));
        }

        if (position is { } given)
        {
            _ = PdfFitView.HasPosition(fit) ? Finite(given, nameof(position)) : throw new ArgumentException($"The fit {fit.Value} takes no position.", nameof(position));
        }

        return new PdfFitView(fit, position);
    }

    /// <summary>Gives the view of a rectangle of the page, which fills the window.</summary>
    /// <param name="left">The rectangle's distance from the page's left edge.</param>
    /// <param name="top">The rectangle's distance from the page's top edge.</param>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is not finite, or a size is not a positive, finite number.</exception>
    public static PdfRectangleView Rectangle(double left, double top, double width, double height) =>
        new(Finite(left, nameof(left)), Finite(top, nameof(top)), Positive(width, nameof(width)), Positive(height, nameof(height)));

    private static double Finite(double value, string name) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "A distance is finite.");

    private static double Positive(double value, string name) =>
        double.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(name, value, "A size is a positive, finite number.");
}
