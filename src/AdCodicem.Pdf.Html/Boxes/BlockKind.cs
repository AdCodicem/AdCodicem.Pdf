namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>What a block is to what is around it.</summary>
internal enum BlockKind
{
    /// <summary>A part of the flow it is in, whose margins may touch those of what it holds.</summary>
    Flow,

    /// <summary>A part of that flow too, of no element, whose content has the containing block of the one around (CSS 2.2, section 9.2.1.1).</summary>
    Anonymous,

    /// <summary>One with a flow of its own, which no margin goes through: a block formatting context (CSS 2.2, section 9.4.1).</summary>
    Root,

    /// <summary>One of no element with a flow of its own: a text that is an item of a flexible box or of a grid (CSS Flexible Box Layout 1, section 4).</summary>
    AnonymousItem,
}
