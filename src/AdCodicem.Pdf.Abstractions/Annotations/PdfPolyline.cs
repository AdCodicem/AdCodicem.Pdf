namespace AdCodicem.Pdf.Annotations;

/// <summary>A line drawn through several points, which can end in an arrow or in another ending.</summary>
public sealed record PdfPolyline : PdfFilledShape
{
    private PdfPolyline(IReadOnlyList<PdfPoint> points)
    {
        Points = Copied(points, 2, "A line goes through two points at least, which are not all one place.");
    }

    /// <summary>Gets the points the line goes through, in default user space units: two at least.</summary>
    public IReadOnlyList<PdfPoint> Points { get; }

    /// <summary>Gets what the line is ended with at its first point; <see cref="PdfLineEnding.None"/> by default.</summary>
    /// <exception cref="ArgumentException">The value is no ending the standard lists.</exception>
    public PdfLineEnding StartEnding
    {
        get;
        init => field = Checked(value, nameof(StartEnding));
    } = PdfLineEnding.None;

    /// <summary>Gets what the line is ended with at its last point; <see cref="PdfLineEnding.None"/> by default.</summary>
    /// <exception cref="ArgumentException">The value is no ending the standard lists.</exception>
    public PdfLineEnding EndEnding
    {
        get;
        init => field = Checked(value, nameof(EndEnding));
    } = PdfLineEnding.None;

    /// <summary>Draws a line through points.</summary>
    /// <param name="points">Two points at least, in default user space units, not all of them one place.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="points"/> has fewer than two points, or all of them are one place.</exception>
    public static PdfPolyline Through(IReadOnlyList<PdfPoint> points) => new(points);

    /// <summary>Draws a line through points.</summary>
    /// <param name="points">Two points at least, in default user space units, not all of them one place.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="points"/> has fewer than two points, or all of them are one place.</exception>
    public static PdfPolyline Through(IReadOnlyList<PdfPoint> points, Action<PdfPolylineBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(points);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a line through several points.</summary>
    /// <param name="points">Two points at least, in default user space units, not all of them one place.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="points"/> has fewer than two points, or all of them are one place.</exception>
    public static PdfPolylineBuilder CreateBuilder(IReadOnlyList<PdfPoint> points) => new(new PdfPolyline(points));

    /// <summary>Starts a line through several points from this one.</summary>
    /// <returns>A builder that holds what this one holds.</returns>
    public PdfPolylineBuilder ToBuilder() => new(this);
}
