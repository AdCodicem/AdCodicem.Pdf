using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Html.Text.Lines;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A text of a line, in one font and of one style. It is as high as its font, whatever the line is.</summary>
/// <param name="run">Its glyphs.</param>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
/// <param name="width">Its width.</param>
/// <param name="height">Its height.</param>
/// <param name="baseline">Where its letters stand, from its top.</param>
/// <param name="decorations">The lines drawn with it, and with what is around it; null for none.</param>
/// <param name="shift">Where its letters stand, from those of the line, downward, in CSS pixels.</param>
/// <param name="heights">Where the boxes that go over the whole of its line are; null where none does.</param>
internal sealed class TextFragment(TextRun run, ComputedStyle style, BoxSource source, LayoutUnit width, LayoutUnit height, LayoutUnit baseline, DecorationLevel? decorations, double shift, OpenHeights? heights)
    : Fragment(width, height, [], firstLine: null, isClosed: false)
{
    /// <summary>Gets its glyphs.</summary>
    internal TextRun Run { get; } = run;

    /// <summary>Gets its style.</summary>
    internal ComputedStyle Style { get; } = style;

    /// <summary>Gets what it is of.</summary>
    internal BoxSource Source { get; } = source;

    /// <summary>Gets where its letters stand, from its top.</summary>
    internal LayoutUnit Baseline { get; } = baseline;

    /// <summary>Gives the lines drawn with it, in the order they are painted in: an underline and an overline before its letters, a line through them after.</summary>
    /// <returns>The lines, from where its letters stand. They are gathered when they are asked for.</returns>
    internal IReadOnlyList<TextDecoration> ReadDecorations() => decorations?.From(shift, heights) ?? [];
}
