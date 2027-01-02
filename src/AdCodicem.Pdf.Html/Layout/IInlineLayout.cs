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

    /// <summary>Gives the lines of a content, one under the other, each made when it is asked for: a page asks for those it has room for, and a few more.</summary>
    /// <param name="content">The content.</param>
    /// <param name="from">Where the first of them starts: what comes before is on pages before, whose lines may be of another width.</param>
    /// <param name="around">The block whose width they have.</param>
    /// <param name="space">The room that floats leave to each line, which is all of it where there is none.</param>
    /// <param name="boxes">What lays out the boxes in it.</param>
    /// <returns>The lines, from the left of that block, and from the top of the first. One that shows nothing and takes no place is none (CSS 2.2, section 9.4.2).</returns>
    IEnumerable<PlacedLine> LayOut(InlineContent content, InlinePlace from, ContainingBlock around, ILineSpace space, BlockLayout boxes);
}

/// <summary>A line at its place.</summary>
/// <param name="Left">Where its left edge is.</param>
/// <param name="Top">Where its top edge is.</param>
/// <param name="Line">The line.</param>
internal readonly record struct PlacedLine(LayoutUnit Left, LayoutUnit Top, LineFragment Line);
