using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A rectangle drawn on the page, which can be filled.</summary>
public sealed record PdfSquare : PdfFilledShape
{
    private PdfSquare(PdfRectangle area)
    {
        Area = Checked(area);
    }

    /// <summary>Gets the area the rectangle fills, its line included, in default user space units.</summary>
    public PdfRectangle Area { get; }

    /// <summary>Draws a rectangle.</summary>
    /// <param name="area">The area the rectangle fills, its line included, in default user space units.</param>
    /// <returns>The rectangle.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or goes farther than a number a reader holds.</exception>
    public static PdfSquare In(PdfRectangle area) => new(area);

    /// <summary>Draws a rectangle.</summary>
    /// <param name="area">The area the rectangle fills, its line included, in default user space units.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The rectangle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or goes farther than a number a reader holds.</exception>
    public static PdfSquare In(PdfRectangle area, Action<PdfSquareBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(area);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a rectangle.</summary>
    /// <param name="area">The area the rectangle fills, its line included, in default user space units.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or goes farther than a number a reader holds.</exception>
    public static PdfSquareBuilder CreateBuilder(PdfRectangle area) => new(new PdfSquare(area));

    /// <summary>Starts a rectangle from this one.</summary>
    /// <returns>A builder that holds what this one holds.</returns>
    public PdfSquareBuilder ToBuilder() => new(this);
}
