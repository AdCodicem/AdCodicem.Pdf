using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What lines that are only measured are made with: a box among their words has one of the two widths it can do with.</summary>
/// <param name="text">The text.</param>
/// <param name="height">The height of the block it is in; null where it is not known.</param>
/// <param name="isLeast">Whether it is the least width that is asked for.</param>
/// <param name="boxes">What measures the boxes.</param>
/// <param name="fonts">The fonts.</param>
/// <param name="shaper">What makes the glyphs.</param>
/// <param name="hyphens">What cuts words.</param>
/// <param name="cancellationToken">What stops it.</param>
internal sealed class MeasuredLines(LineText text, LayoutUnit? height, bool isLeast, BlockLayout boxes, LineFonts fonts, TextShaper shaper, WordHyphens hyphens, CancellationToken cancellationToken)
    : LineContext(text, width: null, fonts, shaper, hyphens, cancellationToken)
{
    /// <inheritdoc/>
    public override double WidthOf(int item)
    {
        var sizes = boxes.ContributionOf(((InlineAtomic)Text.Content.Items[item]).Box, height);

        return (isLeast ? sizes.Least : sizes.Most).Pixels;
    }

    /// <inheritdoc/>
    public override (LayoutUnit Left, LayoutUnit Top) ShiftOf(ComputedStyle style) => default;
}
