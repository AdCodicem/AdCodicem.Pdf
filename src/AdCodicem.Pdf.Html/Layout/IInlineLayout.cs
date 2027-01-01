using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Puts a text and what is in it in lines.</summary>
internal interface IInlineLayout
{
    /// <summary>Gives the widths of a content that depend on no width around it.</summary>
    /// <param name="content">The content.</param>
    /// <param name="height">The height of the block it is in, which shares of a height are of; null where it is not known.</param>
    /// <param name="boxes">What measures the boxes in it.</param>
    /// <returns>The widths.</returns>
    IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes);

    /// <summary>Gives the lines of a content, the first at the top.</summary>
    /// <param name="content">The content.</param>
    /// <param name="around">The block whose width they have.</param>
    /// <param name="boxes">What lays out the boxes in it.</param>
    /// <returns>The lines, from the left and the top of that block, one under the other. One that shows nothing and takes no place is none (CSS 2.2, section 9.4.2).</returns>
    IReadOnlyList<PlacedFragment> LayOut(InlineContent content, in ContainingBlock around, BlockLayout boxes);
}
