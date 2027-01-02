using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <content>Reads the sizes of the items of a flexible box (CSS Flexible Box Layout 1, sections 4.5 and 9.2), the border and the padding in as all others.</content>
internal readonly partial struct BoxSizing
{
    /// <summary>Gives what <c>flex-basis</c> says, which is what the size in the same direction does where it says nothing.</summary>
    private StyleValue BasisOr(StyleValue size) => _box.Style.Flex.FlexBasis is KeywordValue { Keyword: Keyword.Auto } ? size : _box.Style.Flex.FlexBasis;

    /// <summary>Gives the width an item has before it grows or shrinks, whatever its style holds it to: never less than its border and its padding, even of <c>border-box</c>.</summary>
    /// <param name="available">The width there is, the margins aside.</param>
    /// <param name="height">The height it is given, where it is stretched to one that is known; null where it is not.</param>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The width.</returns>
    internal LayoutUnit BaseWidth(LayoutUnit available, LayoutUnit? height, BlockLayout boxes)
    {
        // Of a percentage of what is not known, and of none that is asked for, what it holds says it.
        if (BasisOr(_box.Style.Box.Width) is var basis && WidthOf(basis, available, boxes) is { } asked)
        {
            return LayoutUnit.Longer(asked, Edges.Across);
        }

        return WidthFrom(height) ?? SizesOf(boxes).Most + Edges.Across;
    }

    /// <summary>Gives the least width of an item: where its style says none, what it holds needs, no more than the width it asks for.</summary>
    /// <param name="available">The width there is, the margins aside.</param>
    /// <param name="height">The height it is given, where it is stretched to one that is known; null where it is not.</param>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The width.</returns>
    internal LayoutUnit LeastWidth(LayoutUnit available, LayoutUnit? height, BlockLayout boxes)
    {
        var style = _box.Style.Box;

        if (style.MinWidth is not KeywordValue { Keyword: Keyword.Auto })
        {
            return LayoutUnit.Longer(WidthOf(style.MinWidth, available, boxes) ?? LayoutUnit.Zero, Edges.Across);
        }

        if (!KeepsContent)
        {
            return Edges.Across;
        }

        var content = Transferred(boxes.SizesOf(_box, HeightWithin).Least + Edges.Across);
        var least = Suggested(content, WidthFrom(HeightOf(style.Height) is { } own ? Held(own) : height), WithEdges(LengthOf(style.Width, _width), Edges.Across));

        return LayoutUnit.Longer(Edges.Across, LayoutUnit.Shorter(least, WithEdges(LengthOf(style.MaxWidth, _width), Edges.Across) ?? LayoutUnit.Max));
    }

    /// <summary>Gives the most width of an item.</summary>
    /// <param name="available">The width there is, the margins aside.</param>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The width; the longest where its style says none.</returns>
    internal LayoutUnit MostWidth(LayoutUnit available, BlockLayout boxes) => WidthOf(_box.Style.Box.MaxWidth, available, boxes) ?? LayoutUnit.Max;

    /// <summary>Gets the height an item asks for before it grows or shrinks; null where what it holds makes it.</summary>
    internal LayoutUnit? BaseHeight => HeightOf(BasisOr(_box.Style.Box.Height)) is { } asked ? LayoutUnit.Longer(asked, Edges.Down) : null;

    /// <summary>Gets whether an item starts from the width its style asks for, which its least width is then no more than: there is no need to know that one until it shrinks.</summary>
    internal bool IsBaseWidthOwn => IsOwn(_box.Style.Box.Width, _box.Style.Box.MinWidth, _width);

    /// <summary>Gets whether it starts from the height its style asks for.</summary>
    internal bool IsBaseHeightOwn => IsOwn(_box.Style.Box.Height, _box.Style.Box.MinHeight, _height);

    private bool IsOwn(StyleValue size, StyleValue least, LayoutUnit? whole) =>
        _box.Style.Flex.FlexBasis is KeywordValue { Keyword: Keyword.Auto } && least is KeywordValue { Keyword: Keyword.Auto } && LengthOf(size, whole) is not null;

    /// <summary>Gives the width of an item that is as wide as its line, whatever a ratio makes of its height.</summary>
    /// <param name="line">The width of the line, the margins aside.</param>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The width, held between the least and the most.</returns>
    internal LayoutUnit WidthStretched(LayoutUnit line, BlockLayout boxes) => WidthHeld(line, line, boxes);

    /// <summary>Gives the width that a ratio makes of the height an item has once it has grown or shrunk, where its style gives it none.</summary>
    /// <param name="height">The height.</param>
    /// <param name="available">The width there is, the margins aside.</param>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The width; null where there is no ratio, or no need of it.</returns>
    internal LayoutUnit? WidthOfRatio(LayoutUnit height, LayoutUnit available, BlockLayout boxes)
    {
        if (!IsWidthAuto || WidthFrom(height) is not { } width)
        {
            return null;
        }

        // It leaves room for what is there, as any width that a height asked for makes.
        var least = IsWidthOfHeight && KeepsContent && _box.Style.Box.MinWidth is KeywordValue { Keyword: Keyword.Auto } ? boxes.SizesOf(_box, HeightWithin).Least + Edges.Across : LayoutUnit.Zero;

        return WidthHeld(LayoutUnit.Longer(width, least), available, boxes);
    }

    /// <summary>Gets whether the width is what a ratio makes of a height that the style asks for.</summary>
    internal bool IsWidthOfHeight => IsWidthAuto && HeightOf(_box.Style.Box.Height) is not null;

    private LayoutUnit WidthHeld(LayoutUnit width, LayoutUnit available, BlockLayout boxes) =>
        LayoutUnit.Longer(Edges.Across, LayoutUnit.Longer(WidthOf(_box.Style.Box.MinWidth, available, boxes) ?? LayoutUnit.Zero, LayoutUnit.Shorter(width, MostWidth(available, boxes))));

    /// <summary>Gives the height that a width and a ratio make.</summary>
    /// <param name="width">The width.</param>
    /// <returns>The height; null where there is no ratio.</returns>
    internal LayoutUnit? HeightFrom(LayoutUnit width) => TryGetRatio(out var ratio) ? ratio.HeightFrom(width, Edges) : null;

    /// <summary>Gets whether the style has the item no lower than what it holds, whatever room there is.</summary>
    internal bool IsNeverLowerThanContent => IsOfContent(_box.Style.Box.MinHeight);

    /// <summary>Gets whether the style has the item no higher than what it holds.</summary>
    internal bool IsNeverHigherThanContent => IsOfContent(_box.Style.Box.MaxHeight);

    /// <summary>Gives whether a height is that of what is there: down, there is one such height, and each of the words for it names it (CSS Sizing 3, section 2.1).</summary>
    private static bool IsOfContent(StyleValue height) => height is KeywordValue { Keyword: Keyword.MinContent or Keyword.MaxContent or Keyword.FitContent };

    /// <summary>Gets whether the least height of an item is that of what it holds, its style saying none.</summary>
    internal bool IsLeastHeightOfContent => _box.Style.Box.MinHeight is KeywordValue { Keyword: Keyword.Auto } && KeepsContent;

    /// <summary>Gets the least height an item asks for, where what it holds is not it.</summary>
    internal LayoutUnit LeastHeight => LayoutUnit.Longer(HeightOf(_box.Style.Box.MinHeight) ?? LayoutUnit.Zero, Edges.Down);

    /// <summary>Gives the least height of an item whose style says none.</summary>
    /// <param name="content">That of what it holds.</param>
    /// <param name="width">Its width, where that is not for its height to say; null elsewhere.</param>
    /// <returns>The height.</returns>
    internal LayoutUnit LeastHeightWith(LayoutUnit content, LayoutUnit? width) =>
        LayoutUnit.Longer(Edges.Down, LayoutUnit.Shorter(Suggested(content, width is { } known ? HeightFrom(known) : null, HeightOf(_box.Style.Box.Height)), MostHeight ?? LayoutUnit.Max));

    /// <summary>Gets whether the style gives the item no height of its own: the line it is in may (section 8.3).</summary>
    internal bool IsHeightAuto => _box.Style.Box.Height is KeywordValue { Keyword: Keyword.Auto };

    /// <summary>Gets whether the style gives it no width of its own.</summary>
    internal bool IsWidthAuto => _box.Style.Box.Width is KeywordValue { Keyword: Keyword.Auto };

    /// <summary>Gets the margins that are <c>auto</c>.</summary>
    internal (bool Top, bool Right, bool Bottom, bool Left) AutoMargins
    {
        get
        {
            var sides = _box.Style.Box;

            return (sides.MarginTop is KeywordValue, sides.MarginRight is KeywordValue, sides.MarginBottom is KeywordValue, sides.MarginLeft is KeywordValue);
        }
    }

    /// <summary>Gets the most height of what the box holds; null where its style says none.</summary>
    internal LayoutUnit? MostInnerHeight => MostHeight is { } most ? LayoutUnit.Longer(most, LeastHeight) - Edges.Down : null;

    /// <summary>Gives the widths an item adds to those of a flexible box whose items are in rows (section 9.9.1): what it holds needs, and no less or no more than it starts from where it does not shrink or grow.</summary>
    /// <param name="wraps">Whether the items may go in several lines: as browsers have it, what one starts from does not hold what it needs then.</param>
    /// <param name="height">The height it is given, where it is stretched to one that is known; null where it is not.</param>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The widths, its margins in.</returns>
    internal IntrinsicSizes ItemContributionOf(bool wraps, LayoutUnit? height, BlockLayout boxes)
    {
        var (least, most) = (LeastWidth(LayoutUnit.Max, height, boxes), MostWidth(LayoutUnit.Max, boxes));
        var basis = BaseWidth(LayoutUnit.Max, height, boxes);
        var margins = Margins.Across;
        var own = IsWidthAuto && WidthFrom(height) is { } width ? new IntrinsicSizes(width + margins, width + margins) : ContributionOf(boxes);
        var flex = _box.Style.Flex;
        var (grows, shrinks) = (flex.FlexGrow > 0, flex.FlexShrink > 0);

        return new IntrinsicSizes(Within(own.Least - margins, grows || wraps, shrinks || wraps), Within(own.Most - margins, grows, shrinks));

        LayoutUnit Within(LayoutUnit width, bool mayBeMore, bool mayBeLess)
        {
            width = mayBeMore ? width : LayoutUnit.Shorter(width, basis);
            width = mayBeLess ? width : LayoutUnit.Longer(width, basis);

            return LayoutUnit.Longer(least, LayoutUnit.Shorter(width, most)) + margins;
        }
    }

    private LayoutUnit? WidthFrom(LayoutUnit? height) => height is { } known && TryGetRatio(out var ratio) ? ratio.WidthFrom(known, Edges) : null;

    /// <summary>Gives the least size that what an item holds asks for, from that, from what a ratio makes of its other size, and from the size it asks for (section 4.5).</summary>
    private LayoutUnit Suggested(LayoutUnit content, LayoutUnit? transferred, LayoutUnit? specified)
    {
        if (transferred is { } other)
        {
            content = _box is ReplacedBox ? LayoutUnit.Shorter(content, other) : LayoutUnit.Longer(content, other);
        }

        return specified is { } asked ? LayoutUnit.Shorter(content, asked) : content;
    }
}
