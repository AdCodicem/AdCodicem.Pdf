using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text.Lines;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>
/// What is put in lines together: one text, and over it, one after the other, what starts, what ends and what is in it. Flat, since the order of letters, their
/// shapes and the places a line may break at are read across elements.
/// </summary>
/// <remarks>
/// The white space of the text is processed but for what depends on where the lines end (CSS Text 3, section 4.1.1): every line feed left in it ends a line. A
/// box it holds is there as U+FFFC. Letters are those of the document: <c>text-transform</c> is left to what shapes them.
/// </remarks>
/// <param name="style">The style of the block the lines are in.</param>
/// <param name="text">The text.</param>
/// <param name="items">What is over it.</param>
/// <param name="around">The innermost of the inline boxes that a block cut and that go on here; null where there is none.</param>
internal sealed class InlineContent(ComputedStyle style, string text, IReadOnlyList<InlineItem> items, InlineLevel? around)
{
    /// <summary>What stands for a box in the text.</summary>
    internal const char Object = '\uFFFC';

    /// <summary>Gets the style of the block the lines are in.</summary>
    internal ComputedStyle Style { get; } = style;

    /// <summary>Gets the text.</summary>
    internal string Text { get; } = text;

    /// <summary>Gets what is over the text.</summary>
    internal IReadOnlyList<InlineItem> Items { get; } = items;

    /// <summary>Gets the places, in order, where a line may end after a space whose own style does not let it: a space that is lost came after it, whose style does.</summary>
    internal IReadOnlyList<int> Wraps { get; init; } = [];

    /// <summary>Gets the styles of the blocks around the text, and of what those are in, that have lines drawn along it; null for none.</summary>
    internal DecoratedStyle? Decorated { get; init; }

    /// <summary>Gets the <c>unicode-bidi</c> of the element the lines are in, which a block of its lines alone has as well.</summary>
    internal Keyword Bidi { get; init; } = style.Box.UnicodeBidi;

    /// <summary>Gets a value indicating whether nothing of the element the lines are in is before them: its first line is theirs.</summary>
    internal bool IsFirst { get; init; } = true;

    /// <summary>
    /// Gets the innermost of the inline boxes that a block cut and that go on here: they have no start here, as one that has no end here goes on after another
    /// block. Null where there is none.
    /// </summary>
    internal InlineLevel? Around { get; } = around;

    /// <summary>Gets or sets what its lines are made from, which those of the next page go on with; null before the first line, and after the last.</summary>
    internal LineText? Lines { get; set; }

    /// <summary>Gets what the margins of the pages are given along the text, in its order.</summary>
    internal IReadOnlyList<InlineMark> Marks { get; init; } = [];
}

/// <summary>An inline box that is open, and the one it is in.</summary>
/// <remarks>A chain, not a list of its own for each content: a document can cut as many boxes as it likes as often as it likes.</remarks>
/// <param name="Box">The box.</param>
/// <param name="Outer">The one it is in; null where it is in the block itself.</param>
internal sealed record InlineLevel(InlineBox Box, InlineLevel? Outer);

/// <summary>A box of a line, which goes around what is between its start and its end, on as many lines as that takes.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
internal sealed class InlineBox(ComputedStyle style, BoxSource source)
{
    /// <summary>Gets its style.</summary>
    internal ComputedStyle Style { get; } = style;

    /// <summary>Gets what it is of.</summary>
    internal BoxSource Source { get; } = source;

    /// <summary>Gets where it starts among the boxes of the document (<see cref="Box.Order"/>).</summary>
    internal int Order { get; init; }
}

/// <summary>What the margins of the pages are given at a place of a text put in lines, which takes none there.</summary>
/// <param name="Start">Where in the text.</param>
/// <param name="Assignment">What is given.</param>
internal readonly record struct InlineMark(int Start, PageAssignment Assignment);

/// <summary>What is at a place of a text put in lines.</summary>
internal closed record InlineItem;

/// <summary>The start of an inline box.</summary>
/// <param name="Box">The box.</param>
internal sealed record InlineStart(InlineBox Box) : InlineItem;

/// <summary>The end of an inline box.</summary>
/// <param name="Box">The box.</param>
internal sealed record InlineEnd(InlineBox Box) : InlineItem;

/// <summary>A part of the text, of one style.</summary>
/// <param name="Start">Where it starts in the text.</param>
/// <param name="Length">Its length, which is not zero.</param>
/// <param name="Style">Its style: that of what it is in.</param>
/// <param name="Source">What it is of.</param>
internal sealed record InlineText(int Start, int Length, ComputedStyle Style, BoxSource Source) : InlineItem;

/// <summary>A box that is in the line as one character is.</summary>
/// <param name="Start">Where it is in the text.</param>
/// <param name="Box">The box.</param>
internal sealed record InlineAtomic(int Start, Box Box) : InlineItem;

/// <summary>A box that is out of the flow, and has no character in the text: a float, or one whose place, were it in the flow, is there.</summary>
/// <param name="Start">Where it is in the text.</param>
/// <param name="Box">The box.</param>
internal sealed record InlineAside(int Start, Box Box) : InlineItem;

/// <summary>The place, after the end of a line, from where the next is under floats: <c>clear</c> of a <c>br</c>.</summary>
/// <param name="Start">Where it is in the text.</param>
/// <param name="Sides">What its style says.</param>
internal sealed record InlineClear(int Start, Keyword Sides) : InlineItem;
