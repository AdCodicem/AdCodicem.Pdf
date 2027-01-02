using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>The style of a box that has lines drawn along its text, which go on over the boxes in it (CSS Text Decoration 3, section 2).</summary>
/// <remarks>A chain, as <see cref="InlineLevel"/> is.</remarks>
/// <param name="Style">The style.</param>
/// <param name="Outer">That of the nearest such box around it; null where there is none.</param>
internal sealed record DecoratedStyle(ComputedStyle Style, DecoratedStyle? Outer)
{
    /// <summary>Gives those that are of the text in a box.</summary>
    /// <param name="style">The style of the box.</param>
    /// <param name="outer">Those of the text around it.</param>
    /// <returns>Its own first; null for none.</returns>
    internal static DecoratedStyle? In(ComputedStyle style, DecoratedStyle? outer)
    {
        if (style.Box.Display == Keyword.Contents)
        {
            return outer;
        }

        // What is out of the flow, a running element too, or in a line as a character is, has a look of its own.
        if (style.Box.Float != Keyword.None || style.Box.Position is FunctionValue or KeywordValue { Keyword: Keyword.Absolute or Keyword.Fixed }
            || style.Box.Display is Keyword.InlineBlock or Keyword.InlineFlex or Keyword.InlineGrid or Keyword.InlineTable)
        {
            outer = null;
        }

        return style.Decoration.TextDecorationLine is KeywordValue { Keyword: Keyword.None } ? outer : new DecoratedStyle(style, outer);
    }
}
