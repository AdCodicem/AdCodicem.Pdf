using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Gives an item another height without laying it out again, where nothing in it would be at another place for that.</summary>
internal static class ItemHeights
{
    /// <summary>Gives an item with another height.</summary>
    /// <param name="item">What was made of it, on no page.</param>
    /// <param name="height">The height, its border in.</param>
    /// <returns>The item; null where what is in it depends on its height, so that it is to be laid out again.</returns>
    internal static BoxFragment? TryStretch(Fragment item, LayoutUnit height)
    {
        if (item is not BoxFragment whole || IsSeen(whole))
        {
            return null;
        }

        // Nothing stands on a line that is cut away.
        var line = whole.Box is BlockBox { IsClipped: true } && whole.FirstLine?.Baseline > height ? null : whole.FirstLine;

        return new BoxFragment(whole.Box, whole.Width, height, whole.Border, whole.Padding, whole.Children, line, whole.Asides, hasStart: true, hasEnd: true) { Unplaced = whole.Unplaced };
    }

    /// <summary>Gives whether a length of what is in a box, or a place there, is a share of the height of the box.</summary>
    private static bool IsSeen(BoxFragment whole)
    {
        if (whole.Box is not BlockBox box)
        {
            return false;
        }

        // What a flexible box, a grid or a table has more height for goes to its items, its tracks or its rows.
        if (box.Style.Box.Display is not (Keyword.Block or Keyword.ListItem or Keyword.InlineBlock or Keyword.Inline or Keyword.RunIn))
        {
            return true;
        }

        for (var index = 0; index < whole.Asides.Count; index++)
        {
            if (!whole.Asides[index].IsFloat)
            {
                return true;
            }
        }

        return IsSeenIn(box.Content);
    }

    private static bool IsSeenIn(BlockContent content)
    {
        switch (content)
        {
            case BlockChildren children:
                foreach (var child in children)
                {
                    // What is in a block of no element is in the one around.
                    if (child is BlockBox { Kind: BlockKind.Anonymous } lines ? IsSeenIn(lines.Content) : IsShare(child.Style))
                    {
                        return true;
                    }
                }

                return false;

            case InlineContent lines:
                foreach (var item in lines.Items)
                {
                    var style = item switch
                    {
                        InlineAtomic atomic => atomic.Box.Style,
                        InlineAside aside => aside.Box.Style,
                        InlineStart start => start.Box.Style,
                        InlineText or InlineEnd or InlineClear => null,
                    };

                    if (style is not null && IsShare(style))
                    {
                        return true;
                    }
                }

                return false;

            case null:
                return false;
        }
    }

    /// <summary>Gives whether the height of what a box is in says anything of the box.</summary>
    /// <param name="style">The style of the box.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsShare(ComputedStyle style)
    {
        var box = style.Box;

        return IsShare(box.Height) || IsShare(box.MinHeight) || IsShare(box.MaxHeight) || (box.Position is KeywordValue { Keyword: Keyword.Relative } && (IsShare(box.Top) || IsShare(box.Bottom)));
    }

    private static bool IsShare(StyleValue value) => value is PercentageValue or MathValue;
}
