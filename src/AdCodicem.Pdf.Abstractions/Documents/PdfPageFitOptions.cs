namespace AdCodicem.Pdf.Documents;

/// <summary>How a page is fitted to a size (<see cref="IPdfPageGeometry.FitTo"/>). Immutable, and safe to share.</summary>
public sealed record PdfPageFitOptions
{
    /// <summary>Gets the options of a fit given none: no margin, shrunk or grown, centered.</summary>
    public static PdfPageFitOptions Default { get; } = new();

    /// <summary>Gets the margin kept on each side of the size, in points; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or no finite number.</exception>
    public double Margin { get; init => field = PageMargin.Checked(value, nameof(Margin)); }

    /// <summary>Gets how the page is scaled; <see cref="PdfPageFitScale.ShrinkOrGrow"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfPageFitScale"/>'s.</exception>
    public PdfPageFitScale Scale
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Scale), value, "The value is not a scale.");
    }

    /// <summary>Gets where the page stands across the size; <see cref="PdfHorizontalAlignment.Center"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfHorizontalAlignment"/>'s.</exception>
    public PdfHorizontalAlignment HorizontalAlignment
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(HorizontalAlignment), value, "The value is not a horizontal alignment.");
    }

    /// <summary>Gets where the page stands up the size; <see cref="PdfVerticalAlignment.Middle"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfVerticalAlignment"/>'s.</exception>
    public PdfVerticalAlignment VerticalAlignment
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(VerticalAlignment), value, "The value is not a vertical alignment.");
    }

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfPageFitOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfPageFitOptionsBuilder ToBuilder() => new(this);
}
