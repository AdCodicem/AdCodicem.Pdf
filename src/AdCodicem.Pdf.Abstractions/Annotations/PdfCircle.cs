using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An ellipse drawn on the page, a circle where its area is square, which can be filled.</summary>
public sealed record PdfCircle : PdfFilledShape
{
    private PdfCircle(PdfRectangle area)
    {
        Area = Checked(area);
    }

    /// <summary>Gets the area the ellipse fills, its line included, in default user space units.</summary>
    public PdfRectangle Area { get; }

    /// <summary>Draws an ellipse.</summary>
    /// <param name="area">The area the ellipse fills, its line included, in default user space units.</param>
    /// <returns>The ellipse.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or goes farther than a number a reader holds.</exception>
    public static PdfCircle In(PdfRectangle area) => new(area);

    /// <summary>Draws an ellipse.</summary>
    /// <param name="area">The area the ellipse fills, its line included, in default user space units.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The ellipse.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or goes farther than a number a reader holds.</exception>
    public static PdfCircle In(PdfRectangle area, Action<PdfCircleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(area);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts an ellipse.</summary>
    /// <param name="area">The area the ellipse fills, its line included, in default user space units.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or goes farther than a number a reader holds.</exception>
    public static PdfCircleBuilder CreateBuilder(PdfRectangle area) => new(new PdfCircle(area));

    /// <summary>Starts an ellipse from this one.</summary>
    /// <returns>A builder that holds what this one holds.</returns>
    public PdfCircleBuilder ToBuilder() => new(this);
}
