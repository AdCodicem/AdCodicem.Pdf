namespace AdCodicem.Pdf.Html.Css;

/// <summary>Says what of CSS this engine applies, for <c>@supports</c> to answer.</summary>
internal interface ICssSupport
{
    /// <summary>
    /// Gives whether the declared level has a declaration, its property and its value (CSS Conditional Rules 3, section 6.1): a custom property always is in it, and
    /// so is one that rightly does nothing on paper, such as <c>cursor</c>, as in a browser that prints. Whether it is <c>!important</c> does not count.
    /// </summary>
    /// <param name="tree">A tree that has the declaration.</param>
    /// <param name="declaration">The declaration.</param>
    /// <returns>Whether it has.</returns>
    bool SupportsDeclaration(CssSyntaxTree tree, in CssNode declaration);

    /// <summary>
    /// Gives whether a selector is matched, every part of it (CSS Conditional Rules 4, section 2.1): what <c>:is()</c> would forgive included.
    /// </summary>
    /// <param name="selector">What is between the parentheses of <c>selector()</c>: one complex selector, and no list.</param>
    /// <param name="namespaces">The namespaces of the stylesheet that asks.</param>
    /// <returns>Whether it is.</returns>
    bool SupportsSelector(CssComponentValues selector, CssNamespaces namespaces);
}
