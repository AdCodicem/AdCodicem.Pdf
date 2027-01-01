namespace AdCodicem.Pdf.Html.Css;

/// <summary>The namespaces a stylesheet declares (CSS Namespaces 3).</summary>
internal sealed class CssNamespaces
{
    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the number of the one of names without a prefix, or -1 where none is declared, and such a name is in any.</summary>
    internal int Default { get; set; } = CssSimpleSelector.AnyNamespace;

    /// <summary>Declares a prefix.</summary>
    /// <param name="prefix">The prefix, whose case counts.</param>
    /// <param name="number">The number of its namespace.</param>
    internal void Declare(string prefix, int number) => _numbers[prefix] = number;

    /// <summary>Declares what a <c>@namespace</c> does, over what declared the same prefix before it (CSS Namespaces 3, section 3).</summary>
    /// <param name="tree">The stylesheet.</param>
    /// <param name="node">The rule.</param>
    /// <param name="names">Gives the number of its namespace.</param>
    /// <returns>Whether it reads as one.</returns>
    internal bool TryDeclare(CssSyntaxTree tree, in CssNode node, CssNames names)
    {
        var values = tree.ValueOf(node);
        values.PassWhiteSpace();
        string? prefix = null;

        if (values.Kind == CssTokenKind.Ident)
        {
            prefix = tree.Tokens.ValueOf(values.Current);
            values.Pass();
            values.PassWhiteSpace();
        }

        if (node.HasBlock || values.PassAddress() is not { } name)
        {
            return false;
        }

        values.PassWhiteSpace();

        if (!values.IsEmpty)
        {
            return false;
        }

        if (prefix is null)
        {
            Default = names.NumberOf(name);
        }
        else
        {
            Declare(prefix, names.NumberOf(name));
        }

        return true;
    }

    /// <summary>Finds the namespace of a prefix.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <param name="number">The number of its namespace.</param>
    /// <returns>Whether it is declared.</returns>
    internal bool TryFind(string prefix, out int number) => _numbers.TryGetValue(prefix, out number);
}
