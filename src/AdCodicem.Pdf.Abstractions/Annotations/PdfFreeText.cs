using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Text written on the page, in a box of its own: plain, with a line to what it is about, or typed as on a form.</summary>
/// <remarks>
/// <para>
/// What it says is its <see cref="PdfAnnotationSpec.Contents"/>: one that says nothing shows its frame and its line alone. It is wrapped to the width of its box, and is upright as the page is shown, whatever its
/// rotation. Its sizes, of the letters and of the frame, are in default user space units, as its area is: points, but on a page with a <c>/UserUnit</c>.
/// </para>
/// <para>
/// A text that does not fit is drawn as far as whole lines do, which is reported (<see cref="PdfOperationCode.AnnotateTextCut"/>), and the annotation
/// says it whole. Where text needs shaping, it is drawn as any text of the library's is
/// (<see cref="AdCodicem.Pdf.Diagnostics.PdfDiagnosticCode.TextShapingRequired"/>).
/// </para>
/// <para>
/// How the text looks is also written for the viewers that edit it (<c>/DA</c>, <c>/DS</c>, <c>/RC</c>), as far as those entries can say it: its family,
/// size, weight, slope, color and alignment, and not its spacings. They draw it again with their own fonts once it is edited. The color of the inside
/// of its frame is its <c>/C</c>, what a reader gives as <see cref="PdfAnnotation.Color"/>; <see cref="PdfMarkupAnnotationSpec.Color"/> is that of the
/// line of a callout, red by default.
/// </para>
/// <para>It needs PDF 1.6, which the save raises the document to.</para>
/// </remarks>
public sealed record PdfFreeText : PdfMarkupAnnotationSpec
{
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);

    private PdfFreeText(PdfRectangle area, string text)
        : base(Red)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (area.IsEmpty)
        {
            throw new ArgumentException("The area is empty.", nameof(area));
        }

        if (!ContentNumber.IsWritable(area.Left) || !ContentNumber.IsWritable(area.Bottom) || !ContentNumber.IsWritable(area.Right) || !ContentNumber.IsWritable(area.Top)
            || !ContentNumber.IsWritable(area.Width) || !ContentNumber.IsWritable(area.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(area), area, "A corner of the area is where no reader holds a number, or the area is larger than one.");
        }

        Area = area;
        Contents = SpecText.Checked(text, nameof(text));
    }

    /// <summary>Gets the box, with its frame where it has one, in default user space units.</summary>
    public PdfRectangle Area { get; }

    /// <summary>Gets how the text looks: <see cref="PdfTextStyle.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfTextStyle Style
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Style));
            field = value;
        }
    } = PdfTextStyle.Default;

    /// <summary>Gets where the lines stand in the width of the box: at its left by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not an alignment.</exception>
    public PdfTextAlignment Alignment
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Alignment), value, "The value is not an alignment.");
    }

    /// <summary>Gets what is around the text, within its area: nothing by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfStampFrame Frame
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Frame));
            field = value;
        }
    } = PdfStampFrame.None;

    /// <summary>Gets what the text is to a viewer: a text in a box by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The tip of the callout is within the area, which no line leads to.</exception>
    public PdfFreeTextKind Kind
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Kind));
            field = value is PdfCalloutFreeText { Tip: var tip } && tip.X >= Area.Left && tip.X <= Area.Right && tip.Y >= Area.Bottom && tip.Y <= Area.Top
                ? throw new ArgumentException("The tip of the callout is within the text's area: no line leads to it.", nameof(Kind))
                : value;
        }
    } = PdfFreeTextKind.Plain;

    /// <summary>Writes a text in an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="text">What it says, a line break where it has one.</param>
    /// <returns>The free text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or <paramref name="text"/> has a lone surrogate.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A corner of <paramref name="area"/> is farther than a reader holds a number, or the area is larger than one.</exception>
    public static PdfFreeText In(PdfRectangle area, string text) => new(area, text);

    /// <summary>Writes a text in an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="text">What it says, a line break where it has one.</param>
    /// <param name="configure">Says the rest.</param>
    /// <returns>The free text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or <paramref name="text"/> has a lone surrogate.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A corner of <paramref name="area"/> is farther than a reader holds a number, or the area is larger than one.</exception>
    public static PdfFreeText In(PdfRectangle area, string text, Action<PdfFreeTextBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = CreateBuilder(area, text);
        configure(builder);
        return builder.Build();
    }

    /// <summary>Starts a text in an upright area.</summary>
    /// <param name="area">The area, in default user space units.</param>
    /// <param name="text">What it says, a line break where it has one.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="area"/> is empty, or <paramref name="text"/> has a lone surrogate.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A corner of <paramref name="area"/> is farther than a reader holds a number, or the area is larger than one.</exception>
    public static PdfFreeTextBuilder CreateBuilder(PdfRectangle area, string text) => new(new PdfFreeText(area, text));

    /// <summary>Starts a free text from this one.</summary>
    /// <returns>A builder that holds what this free text holds.</returns>
    public PdfFreeTextBuilder ToBuilder() => new(this);
}
