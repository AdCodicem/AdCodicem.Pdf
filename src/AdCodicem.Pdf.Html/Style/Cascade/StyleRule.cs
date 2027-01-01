using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>A style rule, whose selectors are in an index.</summary>
/// <param name="Block">What it declares.</param>
/// <param name="Level">Where it is in the cascade.</param>
/// <param name="Next">The index of the next rule that has the same selectors, as declarations after a nested rule do; -1 for none.</param>
internal readonly record struct StyleRule(DeclarationBlock Block, CascadeLevel Level, int Next);

/// <summary>A rule that matches an element, or a part of it, with the most specific of its selectors that do.</summary>
/// <param name="Rule">The index of the rule, in order of appearance.</param>
/// <param name="Specificity">The specificity.</param>
internal readonly record struct MatchedRule(int Rule, CssSpecificity Specificity);
