using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Reads the declarations of a rule, or of a <c>style</c> attribute, for the cascade.</summary>
/// <param name="report">Receives what the declared level does not have.</param>
/// <param name="isQuirky">Whether the document is in quirks mode.</param>
/// <param name="isOfPage">Whether the declarations are those of a page, which alone has a sheet: <c>size</c> is no property of an element, nor of a margin box.</param>
internal sealed class DeclarationReader(ICssReport report, bool isQuirky = false, bool isOfPage = false)
{
    private const string UnknownProperty = "A declaration was ignored: its property is not supported.";
    private const string InvalidValue = "A declaration was ignored: its property does not support its value.";

    private readonly PropertyReader _reader = new(isQuirky);
    private readonly List<(PropertyId Property, DeclaredValue Value)> _values = [];

    /// <summary>Reads declarations.</summary>
    /// <param name="tree">The text they are in.</param>
    /// <param name="items">The items of a block, whose rules are passed over, or those of the text.</param>
    /// <param name="into">Receives each declaration that applies, in the order they are written.</param>
    internal void Read(CssSyntaxTree tree, CssNodeRange items, List<StyleDeclaration> into)
    {
        foreach (var index in items)
        {
            ref readonly var node = ref tree[index];

            if (node.Kind != CssNodeKind.Declaration)
            {
                continue;
            }

            var outcome = Read(tree, node, into);

            if (outcome is not (DeclarationOutcome.UnknownProperty or DeclarationOutcome.InvalidValue))
            {
                continue;
            }

            var (line, column) = tree.PositionOf(node);
            var isUnknown = outcome == DeclarationOutcome.UnknownProperty;
            report.Report(
                PdfDiagnosticSeverity.Warning,
                isUnknown ? PdfDiagnosticCode.CssPropertyUnsupported : PdfDiagnosticCode.CssValueUnsupported,
                isUnknown ? UnknownProperty : InvalidValue,
                tree.Source,
                line,
                column);
        }
    }

    /// <summary>Gives whether the declared level has a declaration, as a condition of <c>@supports</c> asks (CSS Conditional Rules 3, section 6.1).</summary>
    /// <param name="tree">The text it is in.</param>
    /// <param name="node">The declaration.</param>
    /// <returns>Whether it has.</returns>
    internal bool Supports(CssSyntaxTree tree, in CssNode node) => Read(tree, node, []) is DeclarationOutcome.Read or DeclarationOutcome.WithoutEffect;

    /// <summary>Reads a declaration.</summary>
    /// <param name="tree">The text it is in.</param>
    /// <param name="node">The declaration.</param>
    /// <param name="into">Receives one for each property it sets.</param>
    /// <returns>What became of it.</returns>
    internal DeclarationOutcome Read(CssSyntaxTree tree, in CssNode node, List<StyleDeclaration> into)
    {
        ref readonly var name = ref tree.NameOf(node);
        var value = tree.ValueOf(node);

        if (tree.Tokens.IsCustomPropertyName(name))
        {
            return ReadCustom(tree, node, into);
        }

        if (!tree.Tokens.TryDecode(name, stackalloc char[CssTokenList.NameLength], out var text) || PropertyTable.Find(text) is not { } property
            || (property is LonghandProperty { Group: StyleGroupId.Sheet } && !isOfPage))
        {
            return DeclarationOutcome.UnknownProperty;
        }

        DeclaredValue? whole = null;

        if (TokenTemplate.HasVariable(value))
        {
            if (TokenTemplate.Read(value) is not { } template)
            {
                return DeclarationOutcome.InvalidValue;
            }

            whole = new VariableValue(template, property, CssPlace.Of(tree, node));
        }
        else if (property is ShorthandProperty { Expansion: ShorthandExpansion.All })
        {
            if (ReadWide(value) is not { } wide)
            {
                return DeclarationOutcome.InvalidValue;
            }

            whole = wide;
        }

        if (property is ShorthandProperty { Expansion: ShorthandExpansion.All } && whole is { } all)
        {
            into.Add(new AllDeclaration(all, node.IsImportant));
            return DeclarationOutcome.Read;
        }

        _values.Clear();

        if (whole is { } variable)
        {
            PropertyReader.AddAll(property, variable, _values);
        }
        else if (!_reader.TryRead(property, value, tree.Source.Name, _values))
        {
            return property is ParsedProperty ? DeclarationOutcome.InvalidWithoutEffect : DeclarationOutcome.InvalidValue;
        }

        foreach (var (id, read) in _values)
        {
            into.Add(new PropertyDeclaration(id, read, node.IsImportant));
        }

        return property is ParsedProperty ? DeclarationOutcome.WithoutEffect : DeclarationOutcome.Read;
    }

    private static DeclarationOutcome ReadCustom(CssSyntaxTree tree, in CssNode node, List<StyleDeclaration> into)
    {
        var value = tree.ValueOf(node);
        CustomValue custom;

        if (ReadWide(value) is { } wide)
        {
            custom = wide;
        }
        else if (TokenTemplate.Read(value) is { } template)
        {
            custom = template;
        }
        else
        {
            return DeclarationOutcome.InvalidValue;
        }

        into.Add(new CustomDeclaration(tree.Tokens.ValueOf(tree.NameOf(node)), custom, CssPlace.Of(tree, node), node.IsImportant));

        return DeclarationOutcome.Read;
    }

    private static WideValue? ReadWide(CssComponentValues value) =>
        value.TryReadOnly(out var only) && only.Kind == CssTokenKind.Ident && Keywords.TryFind(only.Tokens, only.Current, out var keyword) ? WideValue.Of(keyword) : null;
}
