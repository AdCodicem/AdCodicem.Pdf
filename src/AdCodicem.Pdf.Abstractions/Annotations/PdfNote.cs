using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A note shown as an icon, whose text a viewer shows in a window: yellow by default. ISO 32000 calls it a text annotation.</summary>
/// <remarks>
/// The icon is 20 points wide and high. Viewers keep it at that size and upright, whatever the zoom and the page's rotation, by its upper left corner.
/// </remarks>
public sealed record PdfNote : PdfColoredAnnotationSpec
{
    /// <summary>How wide and high the icon is.</summary>
    internal const double IconSize = 20;

    private static readonly PdfColor Yellow = new PdfRgbColor(1, 1, 0);

    private PdfNote(PdfPoint position)
        : base(Yellow) => Position = position;

    /// <summary>Gets where the icon's upper left corner is.</summary>
    public PdfPoint Position { get; }

    /// <summary>
    /// Gets the icon the note is shown as; <see cref="PdfNoteIcon.Note"/> by default. One the standard does not name is written, and drawn as that one.
    /// </summary>
    /// <exception cref="ArgumentException">The value is its type's default, which names no icon.</exception>
    public PdfNoteIcon Icon
    {
        get;
        init => field = string.IsNullOrEmpty(value.Value) ? throw new ArgumentException("The value names no icon.", nameof(Icon)) : value;
    } = PdfNoteIcon.Note;

    /// <summary>Gets a value indicating whether the note's window is shown before anyone asks; false by default.</summary>
    public bool IsOpen { get; init; }

    /// <summary>Puts a note at a point.</summary>
    /// <param name="x">Where the icon's left edge is, in default user space units.</param>
    /// <param name="y">Where its upper edge is.</param>
    /// <returns>The note.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfNote At(double x, double y) => new(SpecNumber.Place(x, y));

    /// <summary>Puts a note at a point.</summary>
    /// <param name="x">Where the icon's left edge is, in default user space units.</param>
    /// <param name="y">Where its upper edge is.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The note.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfNote At(double x, double y, Action<PdfNoteBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(x, y);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a note at a point.</summary>
    /// <param name="x">Where the icon's left edge is, in default user space units.</param>
    /// <param name="y">Where its upper edge is.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfNoteBuilder CreateBuilder(double x, double y) => new(At(x, y));

    /// <summary>Starts a note from this one.</summary>
    /// <returns>A builder that holds what this note holds.</returns>
    public PdfNoteBuilder ToBuilder() => new(this);
}
