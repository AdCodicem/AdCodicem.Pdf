namespace AdCodicem.Pdf.Documents;

/// <summary>What is kept blank on the sides of a page, in points of 1/72 inch.</summary>
public sealed record PdfPageMargins
{
    /// <summary>Gives the same margin to the four sides.</summary>
    /// <param name="margin">The margin, 0 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="margin"/> is negative or no finite number.</exception>
    public PdfPageMargins(double margin)
        : this(PageMargin.Checked(margin, nameof(margin)), margin, margin, margin)
    {
    }

    /// <summary>Gives each side its margin, in the order CSS gives them.</summary>
    /// <param name="top">The margin at the top, 0 or more.</param>
    /// <param name="right">The margin on the right.</param>
    /// <param name="bottom">The margin at the bottom.</param>
    /// <param name="left">The margin on the left.</param>
    /// <exception cref="ArgumentOutOfRangeException">A margin is negative or no finite number.</exception>
    public PdfPageMargins(double top, double right, double bottom, double left)
    {
        Top = PageMargin.Checked(top, nameof(top));
        Right = PageMargin.Checked(right, nameof(right));
        Bottom = PageMargin.Checked(bottom, nameof(bottom));
        Left = PageMargin.Checked(left, nameof(left));
    }

    /// <summary>Gets the margin at the top.</summary>
    public double Top { get; }

    /// <summary>Gets the margin on the right.</summary>
    public double Right { get; }

    /// <summary>Gets the margin at the bottom.</summary>
    public double Bottom { get; }

    /// <summary>Gets the margin on the left.</summary>
    public double Left { get; }
}
