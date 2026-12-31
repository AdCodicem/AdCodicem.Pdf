namespace AdCodicem.Pdf.Annotations;

/// <summary>Freehand strokes, as a pen's: each goes through its points, in straight lines, with round ends and corners.</summary>
public sealed record PdfInk : PdfShape
{
    private PdfInk(IReadOnlyList<IReadOnlyList<PdfPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);

        if (strokes.Count == 0 || strokes.Any(static stroke => stroke is not { Count: > 0 }))
        {
            throw new ArgumentException("Freehand strokes are one at least, each through one point at least.", nameof(strokes));
        }

        Strokes = new ValueList<IReadOnlyList<PdfPoint>>([.. strokes.Select(static stroke => new ValueList<PdfPoint>([.. stroke.Select(static point => Checked(point, nameof(strokes)))]))]);
    }

    /// <summary>Gets the points of each stroke, in default user space units: one stroke at least, each of one point at least.</summary>
    public IReadOnlyList<IReadOnlyList<PdfPoint>> Strokes { get; }

    /// <summary>Draws strokes through points.</summary>
    /// <param name="strokes">The points of each stroke, in default user space units: one stroke at least, each of one point at least, which draws a dot.</param>
    /// <returns>The strokes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="strokes"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="strokes"/> is empty, or a stroke of it is null, has no point, or has one farther than a number a reader holds.</exception>
    public static PdfInk Along(IReadOnlyList<IReadOnlyList<PdfPoint>> strokes) => new(strokes);

    /// <summary>Draws strokes through points.</summary>
    /// <param name="strokes">The points of each stroke, in default user space units: one stroke at least, each of one point at least, which draws a dot.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The strokes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="strokes"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="strokes"/> is empty, or a stroke of it is null, has no point, or has one farther than a number a reader holds.</exception>
    public static PdfInk Along(IReadOnlyList<IReadOnlyList<PdfPoint>> strokes, Action<PdfInkBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(strokes);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts freehand strokes.</summary>
    /// <param name="strokes">The points of each stroke, in default user space units: one stroke at least, each of one point at least, which draws a dot.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="strokes"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="strokes"/> is empty, or a stroke of it is null, has no point, or has one farther than a number a reader holds.</exception>
    public static PdfInkBuilder CreateBuilder(IReadOnlyList<IReadOnlyList<PdfPoint>> strokes) => new(new PdfInk(strokes));

    /// <summary>Starts freehand strokes from this one.</summary>
    /// <returns>A builder that holds what this one holds.</returns>
    public PdfInkBuilder ToBuilder() => new(this);
}
