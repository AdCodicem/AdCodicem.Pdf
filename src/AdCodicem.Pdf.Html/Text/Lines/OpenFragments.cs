using System.Collections;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What is on a line the whole of which is in one box or more, each in the one before: they are made when they are read, and let go with that.</summary>
/// <remarks>A document may have hundreds of boxes go on over all its lines: kept, they would be by far the most of what a page holds.</remarks>
/// <param name="heights">Where they are, up and down.</param>
/// <param name="left">Where the text of the line starts.</param>
/// <param name="right">Where it ends, all that is around it in.</param>
/// <param name="children">What is in the innermost of them.</param>
/// <param name="after">What comes after them.</param>
internal sealed class OpenFragments(OpenHeights heights, double left, double right, IReadOnlyList<PlacedFragment> children, IReadOnlyList<PlacedFragment> after) : IReadOnlyList<PlacedFragment>
{
    /// <inheritdoc/>
    public int Count => 1 + after.Count;

    /// <inheritdoc/>
    public PlacedFragment this[int index] => index == 0 ? Make() : after[index - 1];

    /// <inheritdoc/>
    public IEnumerator<PlacedFragment> GetEnumerator()
    {
        yield return Make();

        foreach (var fragment in after)
        {
            yield return fragment;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private PlacedFragment Make()
    {
        var levels = heights.Find();
        var inside = children;

        for (var depth = heights.Innermost.Depth; ; depth--)
        {
            ref readonly var level = ref levels[depth];
            var (box, outer) = (level.Box, level.Box.Outer!);
            var (start, end) = (left + outer.Before + box.Edges.MarginLeft.Pixels, right - outer.After - box.Edges.MarginRight.Pixels);
            var around = outer.Outer is null ? LayoutUnit.Of(left) : LayoutUnit.Of(left + outer.Outer.Before + outer.Edges.MarginLeft.Pixels);
            var placed = new PlacedFragment(
                LayoutUnit.Of(start) - around,
                level.Top - levels[depth - 1].Top,
                new InlineBoxFragment(
                    box.Box!,
                    LayoutUnit.Of(end) - LayoutUnit.Of(start),
                    level.Height,
                    box.Edges.Border,
                    box.Edges.Padding,
                    inside));

            if (depth == 1)
            {
                return placed;
            }

            inside = [placed];
        }
    }
}
