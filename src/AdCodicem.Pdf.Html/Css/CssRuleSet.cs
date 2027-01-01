namespace AdCodicem.Pdf.Html.Css;

/// <summary>The rules of an origin that apply to printed pages, those of every stylesheet in one list: <see cref="CssRuleReader"/> fills it.</summary>
/// <param name="layers">The layers of the origin.</param>
/// <remarks>Dispose it once the cascade is built: the trees of the stylesheets are then given back.</remarks>
internal sealed class CssRuleSet(CssLayers layers) : IDisposable
{
    private readonly List<CssSyntaxTree> _trees = [];

    /// <summary>Gets the layers of the origin.</summary>
    internal CssLayers Layers => layers;

    /// <summary>Gets the style rules in order of appearance (Cascade 5, section 6.1), what a stylesheet imports standing where it imports it.</summary>
    internal List<CssStyleRule> Styles { get; } = [];

    /// <summary>Gets the other rules, in order of appearance.</summary>
    internal List<CssDescriptorRule> Descriptors { get; } = [];

    /// <summary>Gets or sets how long what was read into this set is, as <see cref="Rendering.StylesheetReader"/> counts it: a stylesheet named twice counts twice, its rules being in it twice.</summary>
    internal long Length { get; set; }

    /// <summary>Keeps a stylesheet for as long as the rules read from it.</summary>
    /// <param name="tree">The stylesheet.</param>
    internal void Keep(CssSyntaxTree tree) => _trees.Add(tree);

    /// <summary>
    /// Gives a set that starts with these rules, for a section of the document to have its own after them: what it adds is not in this one, neither its rules nor
    /// its layers, nor does it count how long these are. This one keeps its stylesheets, and is disposed of after it.
    /// </summary>
    /// <returns>The set.</returns>
    internal CssRuleSet Copy()
    {
        var copy = new CssRuleSet(layers.Copy(out var copies));

        foreach (var rule in Styles)
        {
            copy.Styles.Add(rule with { Layer = copies[rule.Layer] });
        }

        foreach (var rule in Descriptors)
        {
            copy.Descriptors.Add(rule with { Layer = copies[rule.Layer] });
        }

        return copy;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var tree in _trees)
        {
            tree.Dispose();
        }

        _trees.Clear();
        Styles.Clear();
        Descriptors.Clear();
    }
}
