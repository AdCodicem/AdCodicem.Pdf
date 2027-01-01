namespace AdCodicem.Pdf.Html.Style;

/// <summary>Gives a position as its distances from the left and from the top, whatever keywords it is written with (CSS Values 4, section 9).</summary>
internal static class Positions
{
    private static readonly PercentageValue Start = new(0);
    private static readonly PercentageValue Center = new(50);
    private static readonly PercentageValue End = new(100);

    /// <summary>Normalizes a position.</summary>
    /// <param name="position">What was read: one to four values, the horizontal ones first.</param>
    /// <returns>A list of two distances.</returns>
    internal static StyleValue Normalize(StyleValue position)
    {
        ReadOnlySpan<StyleValue> parts = position is ListValue list ? list.Items : [position];

        return parts switch
        {
            [KeywordValue { Keyword: Keyword.Top or Keyword.Bottom } vertical] => Pair(Center, Distance(vertical)),
            [var horizontal] => Pair(Distance(horizontal), Center),
            [var horizontal, var vertical] => Pair(Distance(horizontal), Distance(vertical)),
            [var horizontal, KeywordValue vertical, var offset] => Pair(Distance(horizontal), Distance(vertical, offset)),
            [var horizontal, var offset, var vertical] => Pair(Distance(horizontal, offset), Distance(vertical)),
            [var horizontal, var offset, var vertical, var other] => Pair(Distance(horizontal, offset), Distance(vertical, other)),
            _ => position,
        };
    }

    /// <summary>Normalizes the origin of a transformation: a position, and a depth after it.</summary>
    /// <param name="origin">What was read.</param>
    /// <returns>A list of two distances; the depth does nothing on a page.</returns>
    internal static StyleValue NormalizeOrigin(StyleValue origin) =>
        Normalize(origin is ListValue { Items.Length: > 2 } list ? new ListValue(ListSeparator.Space, [.. list.Items[..2]]) : origin);

    private static ListValue Pair(StyleValue horizontal, StyleValue vertical) => new(ListSeparator.Space, horizontal, vertical);

    private static StyleValue Distance(StyleValue edge) => edge is KeywordValue keyword
        ? keyword.Keyword switch { Keyword.Left or Keyword.Top => Start, Keyword.Center => Center, _ => End }
        : edge;

    private static StyleValue Distance(StyleValue edge, StyleValue offset) =>
        edge is KeywordValue { Keyword: Keyword.Right or Keyword.Bottom } ? MathExpression.FromEnd(offset) : offset;
}
