namespace AdCodicem.Pdf.Html.Css;

/// <summary>Answers for an engine that applies no property yet, until the property table does.</summary>
/// <param name="maxSelectorDepth">How many lists of selectors may be within each other.</param>
internal sealed class UnwrittenCssSupport(int maxSelectorDepth) : ICssSupport
{
    /// <inheritdoc/>
    public bool SupportsDeclaration(CssSyntaxTree tree, in CssNode declaration) => tree.Tokens.IsCustomPropertyName(tree.NameOf(declaration));

    /// <inheritdoc/>
    public bool SupportsSelector(CssComponentValues selector, CssNamespaces namespaces) => CssSelectorParser.Supports(selector, namespaces, maxSelectorDepth);
}
