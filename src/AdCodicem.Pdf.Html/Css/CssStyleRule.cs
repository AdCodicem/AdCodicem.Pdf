namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// A style rule as the cascade takes it: declarations side by side, what they select and their layer. The conditions around it hold, and it is in no other: what
/// was nested in it, and the declarations written after that, are rules of their own after it (CSS Nesting 1, sections 3.4 and 5).
/// </summary>
/// <param name="Selectors">What it selects. Two rules may have the same: declarations after a nested rule match and weigh what those before it do.</param>
/// <param name="First">The index of its first declaration in the tree of <paramref name="Selectors"/>.</param>
/// <param name="End">The index past its last.</param>
/// <param name="Layer">Its layer.</param>
internal readonly record struct CssStyleRule(CssRuleSelectors Selectors, int First, int End, CssLayer Layer)
{
    /// <summary>Gets its declarations, one or more, as their indexes in the tree of <see cref="Selectors"/>.</summary>
    internal CssNodeRange Declarations => new(Selectors.Tree, First, End);
}
