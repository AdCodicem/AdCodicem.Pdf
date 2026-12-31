using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A link put on an existing page: a click there leads to another page, a place the document names, another file or an address.</summary>
/// <remarks>
/// <para>
/// Nothing is drawn, unless a frame is asked for (<see cref="Frame"/>): the page shows the link as its text says it.
/// </para>
/// <para>
/// <see cref="PdfAnnotationSpec.Contents"/> is what stands for the link where it is read aloud. In a tagged document, one that says nothing is given where
/// it leads for it: the address, the page, the name.
/// </para>
/// </remarks>
public sealed record PdfLink : PdfAnnotationSpec
{
    private PdfLink(PdfRectangle area, IReadOnlyList<PdfQuad> quads, PdfLinkTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        (Area, Quads, Target) = (area, quads, target);
    }

    /// <summary>Gets the rectangle that holds the link.</summary>
    public PdfRectangle Area { get; }

    /// <summary>
    /// Gets the pieces of lines of text the link lies over (<see cref="Over(IReadOnlyList{PdfQuad}, PdfLinkTarget)"/>), which needs PDF 1.6; empty for one
    /// that is the whole of <see cref="Area"/> (<see cref="In(PdfRectangle, PdfLinkTarget)"/>).
    /// </summary>
    public IReadOnlyList<PdfQuad> Quads { get; }

    /// <summary>Gets where the link leads.</summary>
    public PdfLinkTarget Target { get; }

    /// <summary>Gets the frame viewers draw around the link; null, the default, for none.</summary>
    public PdfLinkFrame? Frame { get; init; }

    /// <summary>Makes pieces of lines of text a link.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <param name="target">Where it leads.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> or <paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area, or has a corner farther than a number a reader holds.</exception>
    public static PdfLink Over(IReadOnlyList<PdfQuad> quads, PdfLinkTarget target) => OfQuads(quads, target);

    /// <summary>Makes pieces of lines of text a link.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <param name="target">Where it leads.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/>, <paramref name="target"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area, or has a corner farther than a number a reader holds.</exception>
    public static PdfLink Over(IReadOnlyList<PdfQuad> quads, PdfLinkTarget target, Action<PdfLinkBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(quads, target);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a link over pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <param name="target">Where it leads.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> or <paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area, or has a corner farther than a number a reader holds.</exception>
    public static PdfLinkBuilder CreateBuilder(IReadOnlyList<PdfQuad> quads, PdfLinkTarget target) => new(OfQuads(quads, target));

    /// <summary>Makes an upright area a link.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="target">Where it leads.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or has a corner farther than a number a reader holds.</exception>
    public static PdfLink In(PdfRectangle area, PdfLinkTarget target) => OfArea(area, target);

    /// <summary>Makes an upright area a link.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="target">Where it leads.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or has a corner farther than a number a reader holds.</exception>
    public static PdfLink In(PdfRectangle area, PdfLinkTarget target, Action<PdfLinkBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(area, target);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a link over an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="target">Where it leads.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or has a corner farther than a number a reader holds.</exception>
    public static PdfLinkBuilder CreateBuilder(PdfRectangle area, PdfLinkTarget target) => new(OfArea(area, target));

    /// <summary>Starts a link from this one.</summary>
    /// <returns>A builder that holds what this link holds.</returns>
    public PdfLinkBuilder ToBuilder() => new(this);

    private static PdfLink OfQuads(IReadOnlyList<PdfQuad> quads, PdfLinkTarget target)
    {
        var held = PdfTextMarkup.Checked(quads);

        foreach (var quad in held)
        {
            foreach (var corner in (ReadOnlySpan<PdfPoint>)[quad.UpperLeft, quad.UpperRight, quad.LowerLeft, quad.LowerRight])
            {
                ThrowIfFar(corner, nameof(quads));
            }
        }

        return new(PdfTextMarkup.BoundsOf(held), held, target);
    }

    private static PdfLink OfArea(PdfRectangle area, PdfLinkTarget target)
    {
        ThrowIfFar(new PdfPoint(area.Left, area.Bottom), nameof(area));
        ThrowIfFar(new PdfPoint(area.Right, area.Top), nameof(area));
        return area.IsEmpty ? throw new ArgumentException("The area is empty.", nameof(area)) : new(area, ValueList<PdfQuad>.Empty, target);
    }

    private static void ThrowIfFar(PdfPoint corner, string name)
    {
        if (!ContentNumber.IsWritable(corner.X) || !ContentNumber.IsWritable(corner.Y))
        {
            throw new ArgumentException($"The corner {corner} is farther than a number a reader holds.", name);
        }
    }
}
