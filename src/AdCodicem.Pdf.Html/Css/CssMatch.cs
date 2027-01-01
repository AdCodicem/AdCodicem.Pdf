namespace AdCodicem.Pdf.Html.Css;

/// <summary>A rule that matches an element, or a part of it.</summary>
/// <param name="Rule">The rule, as it was added.</param>
/// <param name="Specificity">The specificity of the selector that matches.</param>
/// <param name="PseudoElement">The part of the element it is of.</param>
internal readonly record struct CssMatch(int Rule, CssSpecificity Specificity, CssPseudoElement PseudoElement);
