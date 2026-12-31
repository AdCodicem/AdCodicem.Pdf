using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Text underlined, with a line along the foot of each piece: red by default.</summary>
/// <remarks>The line's width follows the height of the text, and what is drawn reaches a little below the quads.</remarks>
public sealed record PdfUnderline : PdfTextMarkup
{
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);

    private PdfUnderline(IReadOnlyList<PdfQuad> quads)
        : base(quads, Red)
    {
    }

    /// <summary>Underlines pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The underline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfUnderline Over(IReadOnlyList<PdfQuad> quads) => new(quads);

    /// <summary>Underlines pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The underline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfUnderline Over(IReadOnlyList<PdfQuad> quads, Action<PdfUnderlineBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(quads);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Underlines an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <returns>The underline.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfUnderline Over(PdfRectangle area) => new(QuadsOf(area));

    /// <summary>Underlines an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The underline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfUnderline Over(PdfRectangle area, Action<PdfUnderlineBuilder> configure) => Over(QuadsOf(area), configure);

    /// <summary>Starts an underline of pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfUnderlineBuilder CreateBuilder(IReadOnlyList<PdfQuad> quads) => new(new PdfUnderline(quads));

    /// <summary>Starts an underline from this one.</summary>
    /// <returns>A builder that holds what this underline holds.</returns>
    public PdfUnderlineBuilder ToBuilder() => new(this);
}
