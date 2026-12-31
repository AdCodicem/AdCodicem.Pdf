using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The mark of a text to insert, a caret under the line: red by default.</summary>
/// <remarks>It needs PDF 1.5: the save raises the document to it, and PDF/A-1 forbids it.</remarks>
public sealed record PdfCaret : PdfColoredAnnotationSpec
{
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);

    private PdfCaret(PdfPoint position)
        : base(Red) => Position = position;

    /// <summary>Gets where the caret points at: its tip, which is its highest point.</summary>
    public PdfPoint Position { get; }

    /// <summary>Gets how high the caret is, and how wide, in default user space units: 8 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0, or is over a billion.</exception>
    public double Height
    {
        get;
        init => field = SpecNumber.Length(value, nameof(Height));
    } = 8;

    /// <summary>Gets a value indicating whether a new paragraph is to be inserted, whose mark is drawn beside the caret; false by default.</summary>
    public bool IsParagraph { get; init; }

    /// <summary>Marks a text to insert at a point.</summary>
    /// <param name="x">Where the text is to be inserted, in default user space units: the caret's middle.</param>
    /// <param name="y">Where the caret's tip is: the line's baseline, or a little under it.</param>
    /// <returns>The caret.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfCaret At(double x, double y) => new(SpecNumber.Place(x, y));

    /// <summary>Marks a text to insert at a point.</summary>
    /// <param name="x">Where the text is to be inserted, in default user space units: the caret's middle.</param>
    /// <param name="y">Where the caret's tip is: the line's baseline, or a little under it.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The caret.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfCaret At(double x, double y, Action<PdfCaretBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(x, y);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a caret at a point.</summary>
    /// <param name="x">Where the text is to be inserted, in default user space units: the caret's middle.</param>
    /// <param name="y">Where the caret's tip is: the line's baseline, or a little under it.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfCaretBuilder CreateBuilder(double x, double y) => new(At(x, y));

    /// <summary>Starts a caret from this one.</summary>
    /// <returns>A builder that holds what this caret holds.</returns>
    public PdfCaretBuilder ToBuilder() => new(this);
}
