namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The widths of a content that depend on nothing around it (CSS Sizing 3, section 2.1).</summary>
/// <param name="Least">With every break taken: <c>min-content</c>.</param>
/// <param name="Most">With none but those that are forced: <c>max-content</c>.</param>
internal readonly record struct IntrinsicSizes(LayoutUnit Least, LayoutUnit Most)
{
    /// <summary>Gives the width the content takes of what there is.</summary>
    /// <param name="available">What there is.</param>
    /// <returns>That, no more than the content asks for, and no less than it needs.</returns>
    internal LayoutUnit Fit(LayoutUnit available) => LayoutUnit.Longer(Least, LayoutUnit.Shorter(Most, available));
}
