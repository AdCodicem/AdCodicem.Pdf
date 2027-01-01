namespace AdCodicem.Pdf.Html.Css;

/// <summary>The simple selectors one element must match, and where it is from the element on its left.</summary>
/// <param name="Combinator">Where it is from the one on its left: <see cref="CssCombinator.Descendant"/> for the first, unless the selector is relative.</param>
/// <param name="Start">The index of its first simple selector.</param>
/// <param name="Count">How many it has: none for <c>*</c>.</param>
internal readonly record struct CssCompoundSelector(CssCombinator Combinator, int Start, int Count);
