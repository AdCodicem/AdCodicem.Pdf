using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>The floats of a text whose widths are asked for: with all the room there is, those of a line are beside one another, unless <c>clear</c> has one under those before it.</summary>
/// <param name="content">The text, and what is in it.</param>
/// <param name="height">The height of the block it is in; null where it is not known.</param>
/// <param name="boxes">What measures the boxes.</param>
internal sealed class MeasuredAsides(InlineContent content, LayoutUnit? height, BlockLayout boxes) : ILineAsides
{
    /// <summary>What the floats of each side take, those that are beside one another, and the most there was of both.</summary>
    private double _left;
    private double _right;
    private double _most;

    /// <inheritdoc/>
    public double Meet(int item, double used, double available)
    {
        if (content.Items[item] is InlineAside { Box: { Placing: BoxPlacing.Float } box })
        {
            var isRightToLeft = content.Style.IsRightToLeft;
            var clear = FloatSides.ClearOf(box.Style.Box.Clear, isRightToLeft);
            _left = clear is Keyword.Left or Keyword.Both ? 0 : _left;
            _right = clear is Keyword.Right or Keyword.Both ? 0 : _right;
            ref var side = ref FloatSides.IsRight(box, isRightToLeft) ? ref _right : ref _left;
            side += Math.Max(boxes.ContributionOf(box, height).Most.Pixels, 0);
            _most = Math.Max(_most, _left + _right);
        }

        return 0;
    }

    /// <summary>Gives how much the floats of a line take, and starts again with the next.</summary>
    /// <returns>The width, in CSS pixels.</returns>
    public double Take()
    {
        var width = _most;
        (_left, _right, _most) = (0, 0, 0);

        return width;
    }

    /// <summary>Gives the width of the widest float, each being under the one before.</summary>
    /// <returns>The width, in CSS pixels.</returns>
    public double Least()
    {
        var width = 0d;

        foreach (var item in content.Items)
        {
            width = item is InlineAside { Box: { Placing: BoxPlacing.Float } box } ? Math.Max(width, boxes.ContributionOf(box, height).Least.Pixels) : width;
        }

        return width;
    }
}
