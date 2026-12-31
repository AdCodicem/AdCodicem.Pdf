using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Text highlighted, which shows through: yellow by default.</summary>
/// <remarks>
/// The color is multiplied with what is behind it, which needs PDF 1.4: the save raises the document to it, and PDF/A-1 forbids it.
/// </remarks>
public sealed record PdfHighlight : PdfTextMarkup
{
    private static readonly PdfColor Yellow = new PdfRgbColor(1, 1, 0);

    private PdfHighlight(IReadOnlyList<PdfQuad> quads)
        : base(quads, Yellow)
    {
    }

    /// <summary>Highlights pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The highlight.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfHighlight Over(IReadOnlyList<PdfQuad> quads) => new(quads);

    /// <summary>Highlights pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The highlight.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfHighlight Over(IReadOnlyList<PdfQuad> quads, Action<PdfHighlightBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(quads);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Highlights an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <returns>The highlight.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfHighlight Over(PdfRectangle area) => new(QuadsOf(area));

    /// <summary>Highlights an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The highlight.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfHighlight Over(PdfRectangle area, Action<PdfHighlightBuilder> configure) => Over(QuadsOf(area), configure);

    /// <summary>Starts a highlight of pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfHighlightBuilder CreateBuilder(IReadOnlyList<PdfQuad> quads) => new(new PdfHighlight(quads));

    /// <summary>Starts a highlight from this one.</summary>
    /// <returns>A builder that holds what this highlight holds.</returns>
    public PdfHighlightBuilder ToBuilder() => new(this);
}
