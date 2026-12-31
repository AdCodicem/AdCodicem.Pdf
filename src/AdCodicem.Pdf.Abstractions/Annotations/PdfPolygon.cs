namespace AdCodicem.Pdf.Annotations;

/// <summary>A line drawn through several points and back to the first, which can be filled.</summary>
/// <remarks>
/// Where its line crosses itself, what is inside is what the line goes round once more one way than the other (the nonzero rule).
/// </remarks>
public sealed record PdfPolygon : PdfFilledShape
{
    private PdfPolygon(IReadOnlyList<PdfPoint> points)
    {
        Points = Copied(points, 3, "A polygon goes through three points at least, which are not all one place.");
    }

    /// <summary>Gets the points the line goes through, in default user space units: three at least.</summary>
    public IReadOnlyList<PdfPoint> Points { get; }

    /// <summary>Draws a line through points, and back to the first.</summary>
    /// <param name="points">Three points at least, in default user space units, not all of them one place.</param>
    /// <returns>The polygon.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="points"/> has fewer than three points, or all of them are one place.</exception>
    public static PdfPolygon Through(IReadOnlyList<PdfPoint> points) => new(points);

    /// <summary>Draws a line through points, and back to the first.</summary>
    /// <param name="points">Three points at least, in default user space units, not all of them one place.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The polygon.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="points"/> has fewer than three points, or all of them are one place.</exception>
    public static PdfPolygon Through(IReadOnlyList<PdfPoint> points, Action<PdfPolygonBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(points);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a polygon.</summary>
    /// <param name="points">Three points at least, in default user space units, not all of them one place.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="points"/> has fewer than three points, or all of them are one place.</exception>
    public static PdfPolygonBuilder CreateBuilder(IReadOnlyList<PdfPoint> points) => new(new PdfPolygon(points));

    /// <summary>Starts a polygon from this one.</summary>
    /// <returns>A builder that holds what this one holds.</returns>
    public PdfPolygonBuilder ToBuilder() => new(this);
}
