using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The room that floats leave to the lines of a block (CSS 2.2, section 9.5), and where what is out of the flow among their words goes.</summary>
/// <remarks>All is from the left and the top of the content of the block, or of what of it is on the page.</remarks>
internal interface ILineSpace
{
    /// <summary>Gives the room at a place. A content that makes no line does not ask.</summary>
    /// <param name="top">The place.</param>
    /// <param name="height">How far down the room has to go: how high the line is, once it is known.</param>
    /// <returns>The room. Where it is narrowed and not even the first word fits, the line goes down to where it changes next.</returns>
    FloatRoom Find(LayoutUnit top, LayoutUnit height);

    /// <summary>Gives the width a box out of the flow takes of a line it is beside, its margins in: nothing for one that is not a float.</summary>
    /// <param name="aside">The box.</param>
    /// <returns>The width.</returns>
    LayoutUnit WidthOf(InlineAside aside);

    /// <summary>Puts a box out of the flow at its place: each once, in the order of the text, when it is known that the line before it has ended, or has room for it.</summary>
    /// <param name="aside">The box.</param>
    /// <param name="top">Where it may start: the top of the line it is beside, or its bottom where that one has no room for it.</param>
    /// <param name="left">Where it would be in the line, were it in the flow, from the side lines start on.</param>
    void Place(InlineAside aside, LayoutUnit top, LayoutUnit left);

    /// <summary>Gives where a line may start that is to be under the floats of some sides.</summary>
    /// <param name="sides">What <c>clear</c> says.</param>
    /// <param name="top">Where the line would start.</param>
    /// <returns>The place.</returns>
    LayoutUnit Clear(Keyword sides, LayoutUnit top);
}
