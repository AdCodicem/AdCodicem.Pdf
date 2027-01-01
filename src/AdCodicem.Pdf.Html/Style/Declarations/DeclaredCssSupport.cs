using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Answers <c>@supports</c> by what the engine reads: the properties and the values of the declared level, and its selectors.</summary>
/// <param name="maxSelectorDepth">How many lists of selectors may be within each other.</param>
internal sealed class DeclaredCssSupport(int maxSelectorDepth) : ICssSupport
{
    private readonly DeclarationReader _reader = new(SilentCssReport.Instance);

    /// <inheritdoc/>
    public bool SupportsDeclaration(CssSyntaxTree tree, in CssNode declaration) => _reader.Supports(tree, declaration);

    /// <inheritdoc/>
    public bool SupportsSelector(CssComponentValues selector, CssNamespaces namespaces) => CssSelectorParser.Supports(selector, namespaces, maxSelectorDepth);
}
