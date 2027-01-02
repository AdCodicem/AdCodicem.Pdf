using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Reads the sides that <c>float</c> and <c>clear</c> ask for, where lines start on one side or the other (CSS Logical Properties 1, section 2.1).</summary>
internal static class FloatSides
{
    /// <summary>Gives whether a float goes to the right.</summary>
    /// <param name="box">The float.</param>
    /// <param name="isRightToLeft">Whether lines start on the right in the block it is in.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsRight(Box box, bool isRightToLeft) => box.Style.Box.Float switch
    {
        Keyword.Right => true,
        Keyword.InlineEnd => !isRightToLeft,
        Keyword.InlineStart => isRightToLeft,
        _ => false,
    };

    /// <summary>Gives the sides whose floats something is to be under.</summary>
    /// <param name="clear">What its style says.</param>
    /// <param name="isRightToLeft">Whether lines start on the right in the block it is in.</param>
    /// <returns><c>left</c>, <c>right</c>, <c>both</c> or <c>none</c>.</returns>
    internal static Keyword ClearOf(Keyword clear, bool isRightToLeft) => clear switch
    {
        Keyword.InlineStart => isRightToLeft ? Keyword.Right : Keyword.Left,
        Keyword.InlineEnd => isRightToLeft ? Keyword.Left : Keyword.Right,
        _ => clear,
    };
}
