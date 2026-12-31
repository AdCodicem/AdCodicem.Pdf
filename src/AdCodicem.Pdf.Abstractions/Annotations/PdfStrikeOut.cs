using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Text struck out, with a line through the middle of each piece: red by default.</summary>
/// <remarks>The line's width follows the height of the text.</remarks>
public sealed record PdfStrikeOut : PdfTextMarkup
{
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);

    private PdfStrikeOut(IReadOnlyList<PdfQuad> quads)
        : base(quads, Red)
    {
    }

    /// <summary>Strikes out pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The strike-out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfStrikeOut Over(IReadOnlyList<PdfQuad> quads) => new(quads);

    /// <summary>Strikes out pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The strike-out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfStrikeOut Over(IReadOnlyList<PdfQuad> quads, Action<PdfStrikeOutBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(quads);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Strikes out an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <returns>The strike-out.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfStrikeOut Over(PdfRectangle area) => new(QuadsOf(area));

    /// <summary>Strikes out an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The strike-out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfStrikeOut Over(PdfRectangle area, Action<PdfStrikeOutBuilder> configure) => Over(QuadsOf(area), configure);

    /// <summary>Starts a strike-out of pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfStrikeOutBuilder CreateBuilder(IReadOnlyList<PdfQuad> quads) => new(new PdfStrikeOut(quads));

    /// <summary>Starts a strike-out from this one.</summary>
    /// <returns>A builder that holds what this strike-out holds.</returns>
    public PdfStrikeOutBuilder ToBuilder() => new(this);
}
