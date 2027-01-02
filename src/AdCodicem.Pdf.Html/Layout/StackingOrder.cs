using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a style says of the order positioned boxes are drawn in (CSS 2.2, section 9.9.1 and appendix E).</summary>
internal static class StackingOrder
{
    /// <summary>Gives whether a box is positioned: it is then drawn over what is in the flow around it, or under.</summary>
    /// <param name="style">Its style.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsPositioned(ComputedStyle style) => style.Box.Position is KeywordValue { Keyword: Keyword.Relative or Keyword.Absolute or Keyword.Fixed or Keyword.Sticky };

    /// <summary>Gives whether a box is drawn as one that is positioned: it is, or it is an item with a level of its own (CSS Flexible Box Layout 1, section 4.3).</summary>
    /// <param name="box">The box.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsPositioned(Box box) => IsPositioned(box.Style) || (box.IsItem && box.Style.Box.ZIndex is NumberValue);

    /// <summary>Gives the <c>z-index</c> of a positioned box: 0 where it is <c>auto</c>.</summary>
    /// <param name="style">Its style.</param>
    /// <returns>The level.</returns>
    internal static double LevelOf(ComputedStyle style) => style.Box.ZIndex is NumberValue { Number: var level } ? level : 0;

    /// <summary>
    /// Gives whether a positioned box has the levels of what is in it to itself: they say nothing beside what is around it. One that is fixed or sticky does
    /// whatever its level (CSS Positioned Layout 3, section 2.1).
    /// </summary>
    /// <param name="style">Its style.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsContext(ComputedStyle style) => style.Box.ZIndex is NumberValue || style.Box.Position is KeywordValue { Keyword: Keyword.Fixed or Keyword.Sticky };
}
