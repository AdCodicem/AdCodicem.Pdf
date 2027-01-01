using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Where something is written, for what is said of it once its text is gone.</summary>
/// <param name="Source">What the text was taken from.</param>
/// <param name="Line">The line there, from 1.</param>
/// <param name="Column">The column there, from 1.</param>
internal readonly record struct CssPlace(CssSource Source, int Line, int Column)
{
    /// <summary>Gives where an item of a text is.</summary>
    /// <param name="tree">The text.</param>
    /// <param name="node">The item.</param>
    /// <returns>Its place.</returns>
    internal static CssPlace Of(CssSyntaxTree tree, in CssNode node)
    {
        var (line, column) = tree.PositionOf(node);

        return new CssPlace(tree.Source, line, column);
    }
}
