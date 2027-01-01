namespace AdCodicem.Pdf.Html.Css;

/// <summary>A selector of <c>@page</c>: what a page must be for the rule to be its own (CSS Paged Media 3, section 4; CSS GCPM 3, section 3.1).</summary>
/// <param name="Name">The name of the page, whose case counts, or nothing where it may have any: <c>auto</c>, in any case, is no page's.</param>
/// <param name="Sides">What the page must be, all at once.</param>
/// <param name="Places">The places it must have, all at once.</param>
/// <param name="Specificity">How specific it is: its name as an id, <c>:first</c>, <c>:blank</c> and <c>:nth()</c> as classes, <c>:left</c> and <c>:right</c> as types.</param>
internal sealed record CssPageSelector(string Name, CssPageSides Sides, IReadOnlyList<CssPagePlace> Places, CssSpecificity Specificity);
