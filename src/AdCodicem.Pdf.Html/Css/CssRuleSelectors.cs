namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The selectors of a style rule as they are written, and the rule they are nested in (CSS Nesting 1). Every <see cref="CssStyleRule"/> made of the same rule has
/// the same one, so that they are parsed once.
/// </summary>
/// <param name="tree">The stylesheet.</param>
/// <param name="node">The index of the rule.</param>
/// <param name="parent">The selectors <c>&amp;</c> stands for.</param>
internal sealed class CssRuleSelectors(CssSyntaxTree tree, int node, CssRuleSelectors? parent)
{
    /// <summary>Gets the stylesheet they are in.</summary>
    internal CssSyntaxTree Tree => tree;

    /// <summary>Gets the index of the rule in <see cref="Tree"/>.</summary>
    internal int Node => node;

    /// <summary>
    /// Gets the selectors of the style rule around this one, the rules for groups between them aside; null for a rule in none, whose <c>&amp;</c> is the root.
    /// </summary>
    /// <remarks>A stylesheet chooses how many there are one above the other: what follows them must not recurse.</remarks>
    internal CssRuleSelectors? Parent => parent;

    /// <summary>Gets how many rules it is nested in.</summary>
    internal int Depth { get; } = parent is null ? 0 : parent.Depth + 1;

    /// <summary>Gets the selectors: a list, of relative ones where there is a <see cref="Parent"/>.</summary>
    internal CssComponentValues Values => tree.ValueOf(tree[node]);
}
