using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Text underlined in a zigzag, as a doubtful word is: red by default.</summary>
/// <remarks>The line's width follows the height of the text, and what is drawn reaches a little below the quads.</remarks>
public sealed record PdfSquiggly : PdfTextMarkup
{
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);

    private PdfSquiggly(IReadOnlyList<PdfQuad> quads)
        : base(quads, Red)
    {
    }

    /// <summary>Underlines in a zigzag pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The zigzag underline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfSquiggly Over(IReadOnlyList<PdfQuad> quads) => new(quads);

    /// <summary>Underlines in a zigzag pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The zigzag underline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfSquiggly Over(IReadOnlyList<PdfQuad> quads, Action<PdfSquigglyBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(quads);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Underlines in a zigzag an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <returns>The zigzag underline.</returns>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfSquiggly Over(PdfRectangle area) => new(QuadsOf(area));

    /// <summary>Underlines in a zigzag an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The zigzag underline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty.</exception>
    public static PdfSquiggly Over(PdfRectangle area, Action<PdfSquigglyBuilder> configure) => Over(QuadsOf(area), configure);

    /// <summary>Starts a zigzag underline of pieces of lines of text.</summary>
    /// <param name="quads">Where they lie, one at least, each of some area.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="quads"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="quads"/> is empty, or one covers no area.</exception>
    public static PdfSquigglyBuilder CreateBuilder(IReadOnlyList<PdfQuad> quads) => new(new PdfSquiggly(quads));

    /// <summary>Starts a zigzag underline from this one.</summary>
    /// <returns>A builder that holds what this zigzag underline holds.</returns>
    public PdfSquigglyBuilder ToBuilder() => new(this);
}
