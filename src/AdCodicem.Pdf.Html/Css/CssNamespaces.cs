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

    /// <summary>Finds the namespace of a prefix.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <param name="number">The number of its namespace.</param>
    /// <returns>Whether it is declared.</returns>
    internal bool TryFind(string prefix, out int number) => _numbers.TryGetValue(prefix, out number);
}
