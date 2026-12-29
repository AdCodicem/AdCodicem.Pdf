using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where a mark stands on each page: one of nine places of the page as its reader sees it, and how far from there. Immutable, and
/// safe to share.
/// </summary>
/// <remarks>
/// A page shown turned (<c>/Rotate</c>) has its top where the reader sees it, and a mark there reads upright. Distances are in
/// points on paper, whatever the page's <c>/UserUnit</c>.
/// </remarks>
public sealed record PdfMarkPlace
{
    /// <summary>Gets the middle of the visible area.</summary>
    public static PdfMarkPlace Center { get; } = new();

    /// <summary>Gets which of the nine places it is; <see cref="PdfMarkAnchor.Center"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfMarkAnchor"/>'s.</exception>
    public PdfMarkAnchor Anchor
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Anchor), value, "The value is not a mark's anchor.");
    }

    /// <summary>
    /// Gets how far the mark is, across, from the edge it is at, inward; from the middle, rightward, where it is centered across. In
    /// points, 0 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no finite number a reader holds.</exception>
    public double HorizontalOffset { get; init => field = Checked(value, nameof(HorizontalOffset)); }

    /// <summary>
    /// Gets how far the mark is, up or down, from the edge it is at, inward; from the middle, upward, where it is centered up and
    /// down. In points, 0 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no finite number a reader holds.</exception>
    public double VerticalOffset { get; init => field = Checked(value, nameof(VerticalOffset)); }

    /// <summary>Gets what part of the page the place is counted from; <see cref="PdfMarkArea.VisibleArea"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfMarkArea"/>'s.</exception>
    public PdfMarkArea Area
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Area), value, "The value is not a mark's area.");
    }

    private static double Checked(double value, string name)
    {
        PdfContentWriter.CheckNumber(value, name);
        return value;
    }
}
