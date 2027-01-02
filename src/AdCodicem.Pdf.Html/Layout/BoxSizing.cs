using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Reads the sizes a style asks for, all of them given with the border and the padding in (CSS 2.2, sections 8 and 10; CSS Sizing 3 and 4).</summary>
internal readonly struct BoxSizing
{
    private readonly Box _box;

    /// <summary>What a share of the width is of; null where the width is asked for before it is known.</summary>
    private readonly LayoutUnit? _width;

    private readonly LayoutUnit? _height;

    /// <summary>Reads the border and the padding of a box in what it is laid out in.</summary>
    /// <param name="box">The box.</param>
    /// <param name="around">What it is in.</param>
    internal BoxSizing(Box box, in ContainingBlock around)
        : this(box, around.Width, around.Height, around.Sides, around.Ends)
    {
    }

    /// <summary>Reads the border and the padding of a box.</summary>
    /// <param name="box">The box.</param>
    /// <param name="width">What a share of the width is of, and one of the padding and of the margins on every side; null where it is not known.</param>
    /// <param name="height">What a share of the height is of; null where it is not known.</param>
    /// <param name="sides">What one of the padding and of the margins is of, where that is not the width.</param>
    /// <param name="ends">What one of those above and below is of, where that is not the same.</param>
    internal BoxSizing(Box box, LayoutUnit? width, LayoutUnit? height, LayoutUnit? sides = null, LayoutUnit? ends = null)
    {
        sides ??= width;
        ends ??= sides;
        (_box, _width, _height) = (box, width, height);
        var (border, asked) = (box.Style.Border, box.Style.Box);
        Border = new BoxEdges(LayoutUnit.Of(border.BorderTopWidth), LayoutUnit.Of(border.BorderRightWidth), LayoutUnit.Of(border.BorderBottomWidth), LayoutUnit.Of(border.BorderLeftWidth));
        Padding = new BoxEdges(EdgeOf(asked.PaddingTop, ends), EdgeOf(asked.PaddingRight, sides), EdgeOf(asked.PaddingBottom, ends), EdgeOf(asked.PaddingLeft, sides));
        Margins = new BoxEdges(EdgeOf(asked.MarginTop, ends), EdgeOf(asked.MarginRight, sides), EdgeOf(asked.MarginBottom, ends), EdgeOf(asked.MarginLeft, sides));

        static LayoutUnit EdgeOf(StyleValue value, LayoutUnit? of) => LengthOf(value, of) ?? LayoutUnit.Zero;
    }

    /// <summary>Gets the border.</summary>
    internal BoxEdges Border { get; }

    /// <summary>Gets the padding.</summary>
    internal BoxEdges Padding { get; }

    /// <summary>Gets the margins, those that are <c>auto</c> being none.</summary>
    internal BoxEdges Margins { get; }

    /// <summary>Gets the border and the padding.</summary>
    internal BoxEdges Edges => Border + Padding;

    /// <summary>Gets whether what goes out of the box is there to be seen or cut, rather than scrolled to: its least size is then that of what it holds (CSS Sizing 4, section 5.1).</summary>
    private bool KeepsContent => KeepsContentOf(_box.Style);

    private static bool KeepsContentOf(ComputedStyle style) => style.Box.OverflowX is Keyword.Visible or Keyword.Clip;

    /// <summary>Gives whether a height that comes of the width alone leaves room for what is there (CSS Sizing 4, section 5.1).</summary>
    private static bool Grows(ComputedStyle style) => KeepsContentOf(style) && style.Box.MinHeight is KeywordValue { Keyword: Keyword.Auto };

    /// <summary>Gets how far from its place in the flow the box is painted.</summary>
    internal (LayoutUnit Left, LayoutUnit Top) Shift => ShiftOf(_box.Style, _width, _height, IsAroundRightToLeft);

    /// <summary>
    /// Gives how far from its place in the flow a box is painted (CSS 2.2, section 9.4.3). One that is <c>sticky</c> is at that place: it moves as what is around it
    /// scrolls, and a page does not.
    /// </summary>
    /// <param name="style">Its style.</param>
    /// <param name="around">What it is in.</param>
    /// <returns>How far to the right, and down.</returns>
    internal static (LayoutUnit Left, LayoutUnit Top) ShiftOf(ComputedStyle style, in ContainingBlock around) => ShiftOf(style, around.Width, around.Height, around.IsRightToLeft);

    private static (LayoutUnit Left, LayoutUnit Top) ShiftOf(ComputedStyle style, LayoutUnit? width, LayoutUnit? height, bool isRightToLeft)
    {
        var sides = style.Box;

        if (sides.Position is not KeywordValue { Keyword: Keyword.Relative })
        {
            return default;
        }

        var (left, right) = (LengthOf(sides.Left, width), LengthOf(sides.Right, width));
        var (top, bottom) = (LengthOf(sides.Top, height), LengthOf(sides.Bottom, height));

        // Where both are asked for, the side that lines start on is the one.
        var across = right is { } other && (left is null || isRightToLeft) ? LayoutUnit.Zero - other : left ?? LayoutUnit.Zero;

        return (across, top ?? (bottom is { } up ? LayoutUnit.Zero - up : LayoutUnit.Zero));
    }

    /// <summary>Gets whether lines start on the right in what the box is in.</summary>
    internal bool IsAroundRightToLeft { get; init; }

    /// <summary>Gives the width of the box.</summary>
    /// <param name="stretched">The width that takes all there is, the margins aside.</param>
    /// <param name="fits">Whether the box takes the width of what it holds rather than all there is, where nothing else is asked for.</param>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The width.</returns>
    internal LayoutUnit WidthIn(LayoutUnit stretched, bool fits, BlockLayout boxes)
    {
        var edges = Edges.Across;
        var width = WidthOf(_box.Style.Box.Width, stretched, boxes);
        var least = WidthOf(_box.Style.Box.MinWidth, stretched, boxes);
        var most = WidthOf(_box.Style.Box.MaxWidth, stretched, boxes) ?? LayoutUnit.Max;

        // A width that a height makes leaves room for what is there, as one that is asked for does not (CSS Sizing 4, section 5.1).
        if (LengthOf(_box.Style.Box.Width, _width) is null && HeightOf(_box.Style.Box.Height) is { } height && TryGetRatio(out var ratio))
        {
            width ??= ratio.WidthFrom(Held(height), Edges);
            least = KeepsContent && _box.Style.Box.MinWidth is KeywordValue { Keyword: Keyword.Auto } ? LayoutUnit.Shorter(boxes.SizesOf(_box, HeightWithin).Least + edges, most) : least;
        }

        width ??= fits ? SizesOf(boxes).Fit(stretched - edges) + edges : Transferred(stretched);

        return LayoutUnit.Longer(edges, LayoutUnit.Longer(least ?? LayoutUnit.Zero, LayoutUnit.Shorter(width.Value, most)));
    }

    /// <summary>Gets the height of the content, where the style gives it. What a block of no element holds is as if the block were not there (CSS 2.2, section 9.2.1.1).</summary>
    private LayoutUnit? HeightWithin =>
        _box is BlockBox { Kind: BlockKind.Anonymous } ? _height
        : HeightOf(_box.Style.Box.Height) is { } height ? Held(height) - Edges.Down
        : null;

    /// <summary>Gives the widths the box takes in what is around it, from those of what it holds: its margins are in, so that they are less than nothing where these are.</summary>
    /// <param name="boxes">Gives the widths of what it holds.</param>
    /// <returns>The widths.</returns>
    internal IntrinsicSizes ContributionOf(BlockLayout boxes)
    {
        var margins = Margins.Across;
        var asked = _box.Style.Box;

        // An image that asks for a share of what it is in gives way (CSS Sizing 3, section 5.2.2).
        var least = _box is ReplacedBox && (IsShare(asked.Width) || IsShare(asked.MaxWidth))
            ? LayoutUnit.Longer(Edges.Across, WidthOf(asked.MinWidth, LayoutUnit.Zero, boxes) ?? LayoutUnit.Zero)
            : WidthIn(LayoutUnit.Zero, fits: true, boxes);

        return new IntrinsicSizes(
            least + margins,
            WidthIn(LayoutUnit.Max, fits: true, boxes) + margins);
    }

    /// <summary>Gives the height of the box where what it holds has no part in it.</summary>
    /// <param name="width">The width of the box.</param>
    /// <returns>The height, which shares of what is in the box are of; null where what it holds makes it.</returns>
    internal LayoutUnit? HeightFor(LayoutUnit width)
    {
        var height = HeightOf(_box.Style.Box.Height) ?? (TryGetRatio(out var ratio) ? ratio.HeightFrom(width, Edges) : null);

        return height is { } found ? Held(found) : null;
    }

    /// <summary>Gives the height of a box that takes all there is.</summary>
    /// <param name="height">What there is; null where that is not known.</param>
    /// <returns>The height, held between the least and the most; null where it is not known.</returns>
    internal LayoutUnit? Stretched(LayoutUnit? height) => height is { } found ? Held(found) : null;

    /// <summary>Gives whether a style makes the height of a box, whatever the box holds.</summary>
    /// <param name="style">The style.</param>
    /// <param name="isKnownAround">Whether the height of what the box is in is known, which a share of it is then too.</param>
    /// <returns>Whether it does.</returns>
    internal static bool GivesHeight(ComputedStyle style, bool isKnownAround) =>
        IsOfItsOwn(style, isKnownAround) || (TryGetRatio(style, out _) && !Grows(style));

    /// <summary>Gives whether a box of a style has a height that shares of it are of, even where what the box holds can make it higher.</summary>
    /// <param name="style">The style.</param>
    /// <param name="isKnownAround">Whether the height of what the box is in is known, which a share of it is then too.</param>
    /// <returns>Whether it has.</returns>
    internal static bool HasHeight(ComputedStyle style, bool isKnownAround) => IsOfItsOwn(style, isKnownAround) || TryGetRatio(style, out _);

    /// <summary>Gives whether what <c>height</c> says is a height, rather than that there is none.</summary>
    private static bool IsOfItsOwn(ComputedStyle style, bool isKnownAround) =>
        style.Box.Height is LengthValue || (isKnownAround && style.Box.Height is PercentageValue or MathValue);

    /// <summary>Gives the height that is asked for what a box holds, its own style asking for none: the rows of a table, which are higher where they need to.</summary>
    /// <param name="style">What asks for it.</param>
    /// <returns>The height; null where none is asked for.</returns>
    internal LayoutUnit? HeightAsked(ComputedStyle style)
    {
        var added = style.Box.BoxSizing == Keyword.ContentBox ? LayoutUnit.Zero : Edges.Down;
        var (height, least) = (LengthOf(style.Box.Height, _height), LengthOf(style.Box.MinHeight, _height));

        height = height is { } given && LengthOf(style.Box.MaxHeight, _height) is { } most ? LayoutUnit.Shorter(given, most) : height;

        return height is null && least is null ? null : LayoutUnit.Longer(height ?? LayoutUnit.Zero, least ?? LayoutUnit.Zero) - added;
    }

    /// <summary>Gets the most the height may be; null where the style says none.</summary>
    internal LayoutUnit? MostHeight => HeightOf(_box.Style.Box.MaxHeight);

    /// <summary>Gives the height of the box, once it is known what is in it takes.</summary>
    /// <param name="given">What <see cref="HeightFor"/> gave.</param>
    /// <param name="content">The height of what it holds, the border and the padding in.</param>
    /// <param name="done">How much of the height the pages before have, which is not in <paramref name="content"/>.</param>
    /// <returns>The height; where pages before have some of it, what is left.</returns>
    internal LayoutUnit HeightWith(LayoutUnit? given, LayoutUnit content, LayoutUnit done)
    {
        if (given is not { } height)
        {
            return Held(content, done);
        }

        return HeightOf(_box.Style.Box.Height) is null && TryGetRatio(out _) && Grows(_box.Style)
            ? Held(LayoutUnit.Longer(height - done, content), done)
            : LayoutUnit.Longer(height - done, LayoutUnit.Zero);
    }

    /// <summary>Gives a height held between the least and the most, without what of it is done.</summary>
    /// <remarks>What is done is taken from the two, and never added to the height: the pages of a document come to more than a length can be.</remarks>
    private LayoutUnit Held(LayoutUnit height, LayoutUnit done = default)
    {
        height = MostHeight is { } most ? LayoutUnit.Shorter(height, most - done) : height;
        height = HeightOf(_box.Style.Box.MinHeight) is { } least ? LayoutUnit.Longer(height, least - done) : height;

        return LayoutUnit.Longer(height, LayoutUnit.Longer(Edges.Down - done, LayoutUnit.Zero));
    }

    /// <summary>Gives the widths of the content: where a height and a ratio make it, no other is asked of what it holds (CSS Sizing 4, section 5).</summary>
    private IntrinsicSizes SizesOf(BlockLayout boxes)
    {
        var edges = Edges.Across;

        if (HeightOf(_box.Style.Box.Height) is { } height && TryGetRatio(out var ratio))
        {
            var width = ratio.WidthFrom(Held(height), Edges) - edges;

            return new IntrinsicSizes(width, width);
        }

        var (least, most) = boxes.SizesOf(_box, HeightWithin);

        return new IntrinsicSizes(Transferred(least + edges) - edges, Transferred(most + edges) - edges);
    }

    /// <summary>Gives a width held to what the least and the most of the height come to by the ratio, where there is one (CSS Sizing 4, section 5.2).</summary>
    private LayoutUnit Transferred(LayoutUnit width)
    {
        if (!TryGetRatio(out var ratio))
        {
            return width;
        }

        width = MostHeight is { } most ? LayoutUnit.Shorter(width, ratio.WidthFrom(most, Edges)) : width;

        return HeightOf(_box.Style.Box.MinHeight) is { } least ? LayoutUnit.Longer(width, ratio.WidthFrom(least, Edges)) : width;
    }

    private LayoutUnit? WidthOf(StyleValue value, LayoutUnit stretched, BlockLayout boxes) => value switch
    {
        KeywordValue { Keyword: Keyword.MinContent } => SizesOf(boxes).Least + Edges.Across,
        KeywordValue { Keyword: Keyword.MaxContent } => SizesOf(boxes).Most + Edges.Across,
        KeywordValue { Keyword: Keyword.FitContent } => SizesOf(boxes).Fit(stretched - Edges.Across) + Edges.Across,
        FunctionValue { Name: Keyword.FitContent } most => LengthOf(most.Arguments, _width) is { } length ? SizesOf(boxes).Fit(length) + Edges.Across : null,
        _ => WithEdges(LengthOf(value, _width), Edges.Across),
    };

    /// <summary>Gives a height, null where it is what the content makes it: <c>auto</c>, a keyword that says so, a share of one that is not known.</summary>
    private LayoutUnit? HeightOf(StyleValue value) => WithEdges(LengthOf(value, _height), Edges.Down);

    private LayoutUnit? WithEdges(LayoutUnit? length, LayoutUnit edges) =>
        length is { } given && _box.Style.Box.BoxSizing == Keyword.ContentBox ? LayoutUnit.Longer(given, LayoutUnit.Zero) + edges : length;

    /// <summary>Gives whether a value depends on what the box is in.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsShare(StyleValue value) => value is PercentageValue or MathValue;

    /// <summary>Gives a length, a share being of a whole.</summary>
    /// <param name="value">The value.</param>
    /// <param name="whole">What a share is of; null where it is not known.</param>
    /// <returns>The length; null for a keyword, and for a share of what is not known.</returns>
    internal static LayoutUnit? LengthOf(StyleValue value, LayoutUnit? whole) => value switch
    {
        LengthValue length => LayoutUnit.Of(length.Pixels),
        PercentageValue share when whole is { } of => LayoutUnit.Of(of.Pixels * share.Percent / 100),
        MathValue sum when whole is { } of => LayoutUnit.Of(sum.PixelsOf(of.Pixels)),
        _ => null,
    };

    /// <summary>Gives the ratio of the box, where it has one that is not degenerate (CSS Sizing 4, section 4).</summary>
    private bool TryGetRatio([NotNullWhen(true)] out Ratio? ratio) => TryGetRatio(_box.Style, out ratio);

    private static bool TryGetRatio(ComputedStyle style, [NotNullWhen(true)] out Ratio? ratio)
    {
        var value = style.Box.AspectRatio;
        var isOfContent = style.Box.BoxSizing == Keyword.ContentBox;

        if (value is ListValue { Separator: ListSeparator.Space, Items: [KeywordValue, var numbers] })
        {
            (value, isOfContent) = (numbers, true);
        }

        var number = value is ListValue { Items: [NumberValue across, NumberValue down] } ? across.Number / down.Number : 0;

        ratio = double.IsFinite(number) && number > 0 ? new Ratio(number, isOfContent) : null;

        return ratio is not null;
    }

    /// <summary>What a width is to a height.</summary>
    /// <param name="Number">The ratio.</param>
    /// <param name="IsOfContent">Whether it is that of the content, rather than that of the border.</param>
    private sealed record Ratio(double Number, bool IsOfContent)
    {
        public LayoutUnit WidthFrom(LayoutUnit height, BoxEdges edges) =>
            IsOfContent ? LayoutUnit.Of((height - edges.Down).Pixels * Number) + edges.Across : LayoutUnit.Of(height.Pixels * Number);

        public LayoutUnit HeightFrom(LayoutUnit width, BoxEdges edges) =>
            IsOfContent ? LayoutUnit.Of((width - edges.Across).Pixels / Number) + edges.Down : LayoutUnit.Of(width.Pixels / Number);
    }
}
