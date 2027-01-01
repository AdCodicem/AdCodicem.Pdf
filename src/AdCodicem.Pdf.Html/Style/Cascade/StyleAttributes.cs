using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Reads the <c>style</c> attributes of a document and of all its sections, each text once as long as it is kept: what is found in one, then or
/// as a style is computed from it, is told at the first element that has it.
/// </summary>
/// <remarks>As <see cref="StyleInterner"/>, it forgets them all once it has <see cref="StyleInterner.MostKept"/>, or those of <see cref="MostCharacters"/>.</remarks>
/// <param name="isQuirky">Whether the document is in quirks mode.</param>
/// <param name="report">Receives what does not read or is not supported.</param>
internal sealed class StyleAttributes(bool isQuirky, ICssReport report)
{
    /// <summary>How long the texts kept may be, in all, beside the last one: an image of each section's own may be in its.</summary>
    internal const int MostCharacters = 1_048_576;

    private readonly DeclarationReader _reader = new(report, isQuirky);
    private readonly Dictionary<string, DeclarationBlock> _blocks = new(StringComparer.Ordinal);
    private readonly List<StyleDeclaration> _declarations = [];
    private long _characters;

    /// <summary>Gives what the attribute of an element declares.</summary>
    /// <param name="tree">The elements.</param>
    /// <param name="index">The element's index.</param>
    /// <param name="locate">Gives where the value of an element's attribute is.</param>
    /// <returns>The declarations, the same block for the same text.</returns>
    internal DeclarationBlock Of(ElementTree tree, int index, Func<int, CssSource> locate)
    {
        ref readonly var element = ref tree[index];

        // Of elements of another language than HTML and SVG, it is an attribute like another (CSS Style Attributes, section 3).
        if (element.AttributeCount == 0
            || !(element.IsHtml || element.Source.NamespaceUri == ElementTree.SvgNamespace)
            || element.Source.GetAttribute("style") is not { Length: > 0 } text)
        {
            return DeclarationBlock.Empty;
        }

        if (_blocks.TryGetValue(text, out var block))
        {
            return block;
        }

        using var declarations = CssParser.ParseDeclarations(text, locate(index), report);
        _declarations.Clear();
        _reader.Read(declarations, declarations.Roots, _declarations);
        block = DeclarationBlock.Of(_declarations);

        _characters += text.Length;

        if (_blocks.Count == StyleInterner.MostKept || _characters > MostCharacters)
        {
            _blocks.Clear();
            _characters = text.Length;
        }

        _blocks.Add(text, block);

        return block;
    }
}
