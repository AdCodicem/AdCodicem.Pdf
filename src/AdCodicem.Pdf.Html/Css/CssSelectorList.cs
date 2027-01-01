namespace AdCodicem.Pdf.Html.Css;

/// <summary>The selectors of a rule as they were read, and what <c>&amp;</c> is in the rules nested in it (CSS Nesting 1, section 4).</summary>
/// <param name="Selectors">Where its selectors are in the lists of its <see cref="CssSelectors"/>.</param>
/// <param name="Elements">Where those of an element are, rather than of a part of one, which <c>&amp;</c> cannot stand for.</param>
/// <param name="Specificity">The specificity of the most specific of <paramref name="Elements"/>, which is that of <c>&amp;</c>.</param>
/// <param name="Depth">How many lists are within each other at most, those of the rules around included.</param>
internal readonly record struct CssSelectorList((int Start, int Count) Selectors, (int Start, int Count) Elements, CssSpecificity Specificity, int Depth);
