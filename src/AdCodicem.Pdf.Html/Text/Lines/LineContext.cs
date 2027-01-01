using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What the lines of a text are made with: the text, the fonts, and the boxes among its words.</summary>
/// <param name="text">The text.</param>
/// <param name="width">The width of the block it is in, which shares are of; null where it is not known.</param>
/// <param name="fonts">The fonts.</param>
/// <param name="shaper">What makes the glyphs.</param>
/// <param name="cancellationToken">What stops it.</param>
internal closed class LineContext(LineText text, LayoutUnit? width, LineFonts fonts, TextShaper shaper, CancellationToken cancellationToken)
{
    /// <summary>Gets the text.</summary>
    public LineText Text => text;

    /// <summary>Gets the fonts.</summary>
    public LineFonts Fonts => fonts;

    /// <summary>Gets the style of the block.</summary>
    public ComputedStyle Style => text.Content.Style;

    /// <summary>Gives what is around the content of an inline box.</summary>
    /// <param name="box">The box.</param>
    /// <returns>It.</returns>
    public InlineEdges EdgesOf(InlineBox box) => InlineEdges.Of(box.Style, width);

    /// <summary>Gives whether an inline box has its border and its padding on each line.</summary>
    /// <param name="box">The box.</param>
    /// <returns>Whether it has.</returns>
    public static bool IsCloned(InlineBox box) => box.Style.Border.BoxDecorationBreak == Keyword.Clone;

    /// <summary>Gives the width a box among the words takes, its margins in.</summary>
    /// <param name="item">It, by its place among the items.</param>
    /// <returns>The width, in CSS pixels.</returns>
    public abstract double WidthOf(int item);

    /// <summary>Has the glyphs made up to a character.</summary>
    /// <param name="place">Its place.</param>
    public void ShapeTo(int place) => text.ShapeTo(place, shaper, cancellationToken);

    /// <summary>Gives a part of a run as a line that starts or ends within it has it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="start">Where the part starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>The part.</returns>
    public TextRun Cut(TextRun run, int start, int end) => shaper.Cut(text.Text, run, start, end);

    /// <summary>Gives how wide a tab is: as far as the next of the places that are all as far apart, from the start of the block (CSS Text 3, section 4.2).</summary>
    /// <param name="across">Where it starts.</param>
    /// <param name="style">Its style.</param>
    /// <returns>Its width, in CSS pixels.</returns>
    public double TabFrom(double across, ComputedStyle style)
    {
        var space = LineFonts.WidthOf(fonts.Write(" ", " ", Style, string.Empty));
        var size = style.Text.TabSize switch
        {
            LengthValue length => length.Pixels,
            NumberValue times => times.Number * space,
            _ => 0,
        };

        if (size <= 0)
        {
            return 0;
        }

        // One too near to be seen is passed over.
        var next = (Math.Floor(across / size) + 1) * size;

        return next - across < space / 2 ? next + size - across : next - across;
    }

    /// <summary>Gives the style of what is at a place, and its language.</summary>
    /// <param name="item">The item, by its place among the others: a text.</param>
    /// <returns>Them.</returns>
    public (ComputedStyle Style, string Language) TextAt(int item) => text.Content.Items[item] is InlineText { Style: var style, Source.Language: var language } ? (style, language) : (Style, string.Empty);
}
