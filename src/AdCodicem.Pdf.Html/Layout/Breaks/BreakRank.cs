namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What ending a page at a place goes against, from the least to the most: the rules are left aside in this order (CSS Fragmentation 3, section 4.4).</summary>
internal enum BreakRank
{
    /// <summary>Nothing.</summary>
    Allowed,

    /// <summary><c>orphans</c> or <c>widows</c>.</summary>
    FewLines,

    /// <summary>An <c>avoid</c>.</summary>
    Avoided,

    /// <summary>An <c>avoid</c>, and <c>orphans</c> or <c>widows</c>.</summary>
    AvoidedWithFewLines,

    /// <summary>
    /// A line, an image, or a box that may not be cut is, where no page has room for it and this one has nothing yet: to put it off would leave a page with nothing.
    /// </summary>
    CutAtTop,

    /// <summary>It is no place for a break, but nothing that shows is cut but a margin, a border or a padding.</summary>
    Edge,

    /// <summary>A line, an image, or a box that may not be cut is.</summary>
    Cut,
}
