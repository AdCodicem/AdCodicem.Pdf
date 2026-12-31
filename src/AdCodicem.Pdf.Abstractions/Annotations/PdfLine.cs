using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A straight line drawn on the page, which can end in an arrow or in another ending, and have a caption.</summary>
public sealed record PdfLine : PdfFilledShape
{
    private PdfLine(PdfPoint start, PdfPoint end)
    {
        (Start, End) = (Checked(start, nameof(start)), Checked(end, nameof(end)));

        if (ContentNumber.Written(start) == ContentNumber.Written(end))
        {
            throw new ArgumentException("A line goes from a place to another.", nameof(end));
        }
    }

    /// <summary>Gets where the line starts, in default user space units.</summary>
    public PdfPoint Start { get; }

    /// <summary>Gets where the line ends, in default user space units.</summary>
    public PdfPoint End { get; }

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

    /// <summary>
    /// Gets a value indicating whether what the annotation says (<see cref="PdfAnnotationSpec.Contents"/>) is written along the line, in its color: in its
    /// middle, where the line leaves it room, and above it where the line is too short, or
    /// under it where the lines that lead to it would cross the caption there; false by default. It reads upright, and above is above, as the page is shown,
    /// whatever its rotation.
    /// </summary>
    /// <remarks>A line break in it is drawn as a space, and nothing is written of an annotation that says nothing.</remarks>
    public bool IsCaptioned { get; init; }

    /// <summary>
    /// Gets how far the line is drawn from its two points, in points, by two lines that lead to it, as a dimension's is: to its left, from its start to its end,
    /// where positive, which is above a line that goes rightward; to its right where negative; 0, the default, to draw it between its points.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no finite number a reader holds.</exception>
    public double LeaderLength
    {
        get;
        init => field = ContentNumber.IsWritable(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(LeaderLength), value, "The length is no finite number a reader holds.");
    }

    /// <summary>Draws a line from a point to another.</summary>
    /// <param name="start">Where it starts, in default user space units.</param>
    /// <param name="end">Where it ends, which is another place.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentException"><paramref name="start"/> and <paramref name="end"/> are one place, or one is farther than a number a reader holds.</exception>
    public static PdfLine Between(PdfPoint start, PdfPoint end) => new(start, end);

    /// <summary>Draws a line from a point to another.</summary>
    /// <param name="start">Where it starts, in default user space units.</param>
    /// <param name="end">Where it ends, which is another place.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="start"/> and <paramref name="end"/> are one place, or one is farther than a number a reader holds.</exception>
    public static PdfLine Between(PdfPoint start, PdfPoint end, Action<PdfLineBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(start, end);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a line.</summary>
    /// <param name="start">Where it starts, in default user space units.</param>
    /// <param name="end">Where it ends, which is another place.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="start"/> and <paramref name="end"/> are one place, or one is farther than a number a reader holds.</exception>
    public static PdfLineBuilder CreateBuilder(PdfPoint start, PdfPoint end) => new(new PdfLine(start, end));

    /// <summary>Starts a line from this one.</summary>
    /// <returns>A builder that holds what this one holds.</returns>
    public PdfLineBuilder ToBuilder() => new(this);
}
