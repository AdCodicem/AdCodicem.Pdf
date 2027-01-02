using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>A box of the document, one in a flow of blocks or one in a line as a character is.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
internal closed class Box(ComputedStyle style, BoxSource source)
{
    private List<PageAssignment>? _starts;
    private List<PageAssignment>? _ends;

    /// <summary>Gets its style.</summary>
    internal ComputedStyle Style { get; } = style;

    /// <summary>Gets what it is of.</summary>
    internal BoxSource Source { get; } = source;

    /// <summary>Gets how it is placed in what is around it: one in a flex container is no float, whatever its style says.</summary>
    internal BoxPlacing Placing { get; init; }

    /// <summary>Gets whether it is an item of a flexible box or of a grid: it is then drawn whole, and its <c>z-index</c> holds though it is not positioned (CSS Flexible Box Layout 1, section 4.3).</summary>
    internal bool IsItem { get; init; }

    /// <summary>Gets where it starts among the boxes of the document: of two that overlap, the one that comes after is drawn over the other. One of no element has that of what it holds.</summary>
    internal int Order { get; init; }

    /// <summary>
    /// Gets or sets the widths of its content that depend on no width around it, null until they are asked for. They are kept since each box that fits its
    /// content asks for those of all that is in it, and is asked again by the one around: with what it is asked for each time, the cost would double at each level.
    /// </summary>
    internal MeasuredContent? Sizes { get; set; }

    /// <summary>Gets what the margins of the pages are given where it starts: by its element, by what comes first in it and is out of the flow, and by what has no box of its own and starts with it.</summary>
    internal IReadOnlyList<PageAssignment> Starts => _starts ?? [];

    /// <summary>Gets what the margins of the pages are given where it ends, by what comes after it and is out of the flow.</summary>
    internal IReadOnlyList<PageAssignment> Ends => _ends ?? [];

    /// <summary>Gives something to the margins of the pages where it starts, before what it gives there already.</summary>
    /// <param name="assignments">What is given.</param>
    internal void AssignBefore(IReadOnlyList<PageAssignment> assignments)
    {
        if (assignments.Count > 0)
        {
            (_starts ??= []).InsertRange(0, assignments);
        }
    }

    /// <summary>Gives something to the margins of the pages where it ends.</summary>
    /// <param name="assignment">What is given.</param>
    internal void AssignAfter(PageAssignment assignment) => (_ends ??= []).Add(assignment);
}

/// <summary>The widths of a content, and the height they were found for.</summary>
/// <remarks>
/// One height is enough. A box is measured while the widths around it are looked for, then as it is laid out, where the height around it may be known at last,
/// from a width and a ratio. Where each of the boxes around gives another height once its width is known, as with a padding that is a share of it, it would be
/// measured once for each of them: <see cref="MostTimes"/> is where the widths found last are kept instead.
/// </remarks>
/// <param name="Height">The height of the content, where the style gives it; null where it is not known.</param>
/// <param name="Sizes">The widths.</param>
/// <param name="Times">How many times they were looked for.</param>
internal readonly record struct MeasuredContent(LayoutUnit? Height, IntrinsicSizes Sizes, int Times)
{
    /// <summary>How many times the widths of a content are looked for. Only as many boxes one in the other, each with such a height, ask for more.</summary>
    internal const int MostTimes = 8;
}

/// <summary>A box that holds blocks, or lines.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
/// <param name="kind">What it is to what is around it.</param>
/// <param name="content">What it holds.</param>
/// <param name="isClipped">Whether what goes out of it is cut, on the sides its style says.</param>
/// <param name="marker">The marker beside it; null where it has none, or has it in its lines.</param>
internal sealed class BlockBox(ComputedStyle style, BoxSource source, BlockKind kind, BlockContent content, bool isClipped = false, BlockBox? marker = null) : Box(style, source)
{
    /// <summary>Gets what it is to what is around it.</summary>
    internal BlockKind Kind { get; } = kind;

    /// <summary>Gets whether it is of no element: what it holds is in a block that other blocks are in.</summary>
    internal bool IsAnonymous => Kind is BlockKind.Anonymous or BlockKind.AnonymousItem;

    /// <summary>Gets whether it has a flow of its own.</summary>
    internal bool HasOwnFlow => Kind is BlockKind.Root or BlockKind.AnonymousItem;

    /// <summary>Gets whether what it holds is the items of a flexible box (CSS Flexible Box Layout 1, section 3).</summary>
    internal bool IsFlexible => Style.Box.Display is Keyword.Flex or Keyword.InlineFlex;

    /// <summary>Gets whether what goes out of it is cut, on the sides its style says.</summary>
    internal bool IsClipped { get; } = isClipped;

    /// <summary>Gets whether its style makes its height, whatever it holds.</summary>
    internal bool IsHeightGiven { get; init; }

    /// <summary>Gets what it holds.</summary>
    internal BlockContent Content { get; } = content;

    /// <summary>Gets the marker of a list item that is beside it, and no part of what it holds; null where it has none, or has it in its lines.</summary>
    internal BlockBox? Marker { get; } = marker;
}

/// <summary>A box whose content is not the document's text: an image. It is empty for now.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
internal sealed class ReplacedBox(ComputedStyle style, BoxSource source) : Box(style, source);

/// <summary>The place, in a line, of a counter of the pages, whose value is known once there are pages. It takes no room.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
/// <param name="counter">What is asked for: <c>counter()</c> or <c>counters()</c>, of <c>page</c> or of <c>pages</c>.</param>
internal sealed class PageCounterBox(ComputedStyle style, BoxSource source, FunctionValue counter) : Box(style, source)
{
    /// <summary>Gets what is asked for.</summary>
    internal FunctionValue Counter { get; } = counter;
}

/// <summary>The room, in a line of the margins of a page, for how many pages there are.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
/// <param name="total">What the room is for.</param>
internal sealed class PageTotalBox(ComputedStyle style, BoxSource source, PageTotal total) : Box(style, source)
{
    /// <summary>Gets what the room is for.</summary>
    internal PageTotal Total { get; } = total;
}
