using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What is done of the room that items, or lines of them, leave (CSS Box Alignment 3, section 5).</summary>
internal enum ContentPlacing
{
    /// <summary>It is shared between the lines, which grow; items put one after the other have it after them.</summary>
    Stretch,

    /// <summary>It is after them, from where they are put.</summary>
    FlexStart,

    /// <summary>It is before them.</summary>
    FlexEnd,

    /// <summary>It is under them, or on the side where the lines of the container end.</summary>
    Start,

    /// <summary>It is on the other side.</summary>
    End,

    /// <summary>It is on the right.</summary>
    Left,

    /// <summary>It is on the left.</summary>
    Right,

    /// <summary>Half of it is on each side.</summary>
    Center,

    /// <summary>It is between them.</summary>
    Between,

    /// <summary>It is around each.</summary>
    Around,

    /// <summary>It is between them and on each side, in equal parts.</summary>
    Evenly,
}

/// <summary>What a style says of the room that items, or lines of them, leave.</summary>
/// <param name="Placing">What is done of it.</param>
/// <param name="IsSafe">Whether those with no room start where the container does, to be seen from their start.</param>
internal readonly record struct ContentAlignment(ContentPlacing Placing, bool IsSafe)
{
    /// <summary>Reads <c>justify-content</c> or <c>align-content</c>.</summary>
    /// <param name="value">Its value.</param>
    /// <returns>What it says.</returns>
    internal static ContentAlignment Of(StyleValue value) => value switch
    {
        // A baseline is that of a box among others like it, which no line here is with.
        ListValue { Items: [KeywordValue { Keyword: Keyword.Last }, _] } => new(ContentPlacing.End, IsSafe: true),
        ListValue { Items: [KeywordValue { Keyword: var overflow }, KeywordValue { Keyword: var place }] } => new(PlacingOf(place), overflow == Keyword.Safe),
        KeywordValue { Keyword: var place } => new(PlacingOf(place), IsSafe: false),
        _ => default,
    };

    private static ContentPlacing PlacingOf(Keyword place) => place switch
    {
        Keyword.FlexStart => ContentPlacing.FlexStart,
        Keyword.FlexEnd => ContentPlacing.FlexEnd,
        Keyword.Start or Keyword.Baseline => ContentPlacing.Start,
        Keyword.End => ContentPlacing.End,
        Keyword.Left => ContentPlacing.Left,
        Keyword.Right => ContentPlacing.Right,
        Keyword.Center => ContentPlacing.Center,
        Keyword.SpaceBetween => ContentPlacing.Between,
        Keyword.SpaceAround => ContentPlacing.Around,
        Keyword.SpaceEvenly => ContentPlacing.Evenly,
        _ => ContentPlacing.Stretch,
    };
}

/// <summary>The room before the first of some things put one after the other, and the room between two of them.</summary>
/// <param name="Before">The room before the first.</param>
/// <param name="Between">What is between two of them, in 64ths of a pixel: the sum of them all is cut to one, and not each.</param>
internal readonly record struct Spacing(LayoutUnit Before, double Between)
{
    /// <summary>Shares the room there is.</summary>
    /// <param name="alignment">What is done of it.</param>
    /// <param name="free">The room; less than nothing where they go out.</param>
    /// <param name="count">How many they are.</param>
    /// <param name="isReversed">Whether they are put from where the container ends.</param>
    /// <param name="isRightFirst">Whether they are put from the right.</param>
    /// <returns>The room before the first, from where they are put, and between two.</returns>
    internal static Spacing Of(ContentAlignment alignment, LayoutUnit free, int count, bool isReversed, bool isRightFirst)
    {
        var (atStart, atEnd) = isReversed ? (free, LayoutUnit.Zero) : (LayoutUnit.Zero, free);

        if (free < LayoutUnit.Zero && (alignment.IsSafe || alignment.Placing is ContentPlacing.Around or ContentPlacing.Evenly))
        {
            return new Spacing(atStart, 0);
        }

        return alignment.Placing switch
        {
            ContentPlacing.FlexEnd => new Spacing(free, 0),
            ContentPlacing.Start => new Spacing(atStart, 0),
            ContentPlacing.End => new Spacing(atEnd, 0),
            ContentPlacing.Left => new Spacing(isRightFirst ? free : LayoutUnit.Zero, 0),
            ContentPlacing.Right => new Spacing(isRightFirst ? LayoutUnit.Zero : free, 0),
            ContentPlacing.Center => new Spacing(new LayoutUnit(free.Count / 2), 0),
            ContentPlacing.Between when free > LayoutUnit.Zero && count > 1 => new Spacing(LayoutUnit.Zero, (double)free.Count / (count - 1)),
            ContentPlacing.Around => new Spacing(new LayoutUnit(free.Count / count / 2), (double)free.Count / count),
            ContentPlacing.Evenly => new Spacing(new LayoutUnit(free.Count / (count + 1)), (double)free.Count / (count + 1)),
            _ => default,
        };
    }

    /// <summary>Gives the room before one of them that the sharing makes.</summary>
    /// <param name="index">Which.</param>
    /// <returns>The room.</returns>
    internal LayoutUnit Of(int index) => Before + new LayoutUnit((int)(Between * index));
}
