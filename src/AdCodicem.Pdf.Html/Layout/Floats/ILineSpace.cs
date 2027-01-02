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

    /// <summary>Gives whether a float may start as high as a place: none is above one that is before it (CSS 2.2, section 9.5.1).</summary>
    /// <param name="top">The place.</param>
    /// <returns>Whether it may, were there room for it.</returns>
    bool HasFloatsFrom(LayoutUnit top);

    /// <summary>Puts a box out of the flow at its place: each once, when it is known that the line before it has ended, or has room for it. Those of a line are all there
    /// before one of the next is; among them floats are in the order of the text, and so are the others.</summary>
    /// <param name="aside">The box.</param>
    /// <param name="top">Where it may start: the top of the line it is beside, or its bottom where that one has no room for it, or where a block would be under what is before it.</param>
    /// <param name="left">Where it would be were it in the flow, from the side lines start on. A float does not read it.</param>
    void Place(InlineAside aside, LayoutUnit top, LayoutUnit left);

    /// <summary>Gives where a line may start that is to be under the floats of some sides.</summary>
    /// <param name="sides">What <c>clear</c> says.</param>
    /// <param name="top">Where the line would start.</param>
    /// <returns>The place.</returns>
    LayoutUnit Clear(Keyword sides, LayoutUnit top);

    /// <summary>Says where the content ends, once its last line is made: no line is where a last <c>br</c> would have one, and what comes next is under the floats it clears all the same.</summary>
    /// <param name="top">Where a line after it would start.</param>
    void End(LayoutUnit top);
}
