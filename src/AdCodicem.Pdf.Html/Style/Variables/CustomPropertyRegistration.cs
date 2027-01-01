using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>What an <c>@property</c> rule says of a custom property (CSS Properties and Values 1, section 2).</summary>
/// <param name="Name">The property's name, hyphens included.</param>
/// <param name="Syntax">What it takes; null for anything.</param>
/// <param name="IsInherited">Whether an element takes its parent's value.</param>
/// <param name="Initial">Its initial value; null where it has none.</param>
internal sealed record CustomPropertyRegistration(CustomPropertyName Name, GrammarNode? Syntax, bool IsInherited, CustomPropertyValue? Initial)
{
    /// <summary>Reads a rule.</summary>
    /// <param name="tree">The stylesheet.</param>
    /// <param name="index">The index of the rule, an <c>@property</c>.</param>
    /// <returns>What it registers; null where the rule is not valid, which registers nothing.</returns>
    internal static CustomPropertyRegistration? Read(CssSyntaxTree tree, int index)
    {
        var tokens = tree.Tokens;

        if (!tree.ValueOf(tree[index]).TryReadOnly(out var name) || name.Kind != CssTokenKind.Ident || !tokens.IsCustomPropertyName(name.Current))
        {
            return null;
        }

        string? syntax = null;
        bool? isInherited = null;
        TokenTemplate? initial = null;

        foreach (var item in tree.ItemsOf(index))
        {
            ref readonly var node = ref tree[item];

            if (node.Kind != CssNodeKind.Declaration)
            {
                continue;
            }

            ref readonly var descriptor = ref tree.NameOf(node);

            if (tokens.ValueIsKeyword(descriptor, "syntax"))
            {
                syntax = tree.ValueOf(node).TryReadOnly(out var text) && text.Kind == CssTokenKind.String ? tokens.ValueOf(text.Current) : syntax;
            }
            else if (tokens.ValueIsKeyword(descriptor, "inherits"))
            {
                isInherited = tree.ValueOf(node).TryReadOnly(out var answer) && answer.Kind == CssTokenKind.Ident
                    ? tokens.ValueIsKeyword(answer.Current, "true") ? true : tokens.ValueIsKeyword(answer.Current, "false") ? false : isInherited
                    : isInherited;
            }
            else if (tokens.ValueIsKeyword(descriptor, "initial-value"))
            {
                initial = TokenTemplate.Read(tree.ValueOf(node)) ?? initial;
            }
        }

        if (syntax is null || isInherited is not { } inherited || !CustomPropertySyntax.TryRead(syntax, out var grammar) || initial is { HasReference: true })
        {
            return null;
        }

        var value = initial?.Expand(CustomPropertyMap.Empty, int.MaxValue, out _, out _);

        if (grammar is not null)
        {
            // An initial value is the same for every element: nothing of it may depend on a font.
            if (value is null || CustomPropertySyntax.ReadValue(grammar, value.Text, tree.Source.Name, new ValueReader()) is not { IsComputed: true } computed)
            {
                return null;
            }

            value = CustomPropertySyntax.ToText(computed, value.Weight, tree.Source.Name);
        }

        return new CustomPropertyRegistration(tokens.ValueOf(name.Current), grammar, inherited, value);
    }
}
