using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Where an item goes across its line (CSS Box Alignment 3, section 6).</summary>
internal enum ItemAlignment
{
    /// <summary>It takes all of the line, where its style gives it no size.</summary>
    Stretch,

    /// <summary>Where lines are put from.</summary>
    FlexStart,

    /// <summary>The other side.</summary>
    FlexEnd,

    /// <summary>The top, or the side where the lines of the container start.</summary>
    Start,

    /// <summary>The other side.</summary>
    End,

    /// <summary>The side where its own lines start.</summary>
    SelfStart,

    /// <summary>The other side.</summary>
    SelfEnd,

    /// <summary>The middle.</summary>
    Center,

    /// <summary>Where its first line stands on that of the others.</summary>
    Baseline,

    /// <summary>Where its last line does.</summary>
    LastBaseline,
}

/// <summary>What a style says of where an item goes across its line.</summary>
/// <param name="Place">Where.</param>
/// <param name="IsSafe">Whether one with no room for it starts where the line does, to be seen from its start.</param>
internal readonly record struct SelfAlignment(ItemAlignment Place, bool IsSafe)
{
    /// <summary>Reads that of an item.</summary>
    /// <param name="item">The style of the item.</param>
    /// <param name="container">That of what it is in.</param>
    /// <returns>Where the item goes.</returns>
    internal static SelfAlignment Of(ComputedStyle item, ComputedStyle container) =>
        Read(item.Flex.AlignSelf is KeywordValue { Keyword: Keyword.Auto } ? container.Flex.AlignItems : item.Flex.AlignSelf);

    private static SelfAlignment Read(StyleValue value) => value switch
    {
        ListValue { Items: [KeywordValue { Keyword: Keyword.Last }, _] } => new(ItemAlignment.LastBaseline, IsSafe: false),
        ListValue { Items: [KeywordValue { Keyword: var overflow }, KeywordValue { Keyword: var place }] } => new(PlaceOf(place), overflow == Keyword.Safe),
        KeywordValue { Keyword: var place } => new(PlaceOf(place), IsSafe: false),
        _ => default,
    };

    private static ItemAlignment PlaceOf(Keyword place) => place switch
    {
        Keyword.FlexStart => ItemAlignment.FlexStart,
        Keyword.FlexEnd => ItemAlignment.FlexEnd,
        Keyword.Start => ItemAlignment.Start,
        Keyword.End => ItemAlignment.End,
        Keyword.SelfStart => ItemAlignment.SelfStart,
        Keyword.SelfEnd => ItemAlignment.SelfEnd,
        Keyword.Center => ItemAlignment.Center,
        Keyword.Baseline => ItemAlignment.Baseline,
        _ => ItemAlignment.Stretch,
    };
}
