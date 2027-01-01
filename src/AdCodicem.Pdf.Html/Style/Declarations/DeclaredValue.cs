namespace AdCodicem.Pdf.Html.Style;

/// <summary>What a declaration gives a property: a value, a keyword every property takes, or a text that is read once its variables are known.</summary>
internal union DeclaredValue(StyleValue, WideValue, VariableValue);

/// <summary>A keyword every property takes.</summary>
/// <param name="Keyword">Which.</param>
internal sealed record WideValue(WideKeyword Keyword)
{
    private static readonly WideValue[] Values = [.. Enum.GetValues<WideKeyword>().Select(keyword => new WideValue(keyword))];

    /// <summary>Gets <c>inherit</c>.</summary>
    internal static WideValue Inherit => Values[(int)WideKeyword.Inherit];

    /// <summary>Gets <c>unset</c>.</summary>
    internal static WideValue Unset => Values[(int)WideKeyword.Unset];

    /// <summary>Gives the value of a keyword.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <returns>The value; null where it is a property's own.</returns>
    internal static WideValue? Of(Keyword? keyword) => keyword switch
    {
        Style.Keyword.Initial => Values[(int)WideKeyword.Initial],
        Style.Keyword.Inherit => Values[(int)WideKeyword.Inherit],
        Style.Keyword.Unset => Values[(int)WideKeyword.Unset],
        Style.Keyword.Revert => Values[(int)WideKeyword.Revert],
        Style.Keyword.RevertLayer => Values[(int)WideKeyword.RevertLayer],
        _ => null,
    };
}

/// <summary>A text with <c>var()</c>, one for all the properties its declaration sets: it is read once for them.</summary>
/// <param name="template">The text.</param>
/// <param name="property">What is declared, which may be a shorthand.</param>
/// <param name="place">Where.</param>
internal sealed class VariableValue(TokenTemplate template, PropertyDefinition property, CssPlace place)
{
    /// <summary>Gets the text.</summary>
    internal TokenTemplate Template { get; } = template;

    /// <summary>Gets what is declared, which may be a shorthand.</summary>
    internal PropertyDefinition Property { get; } = property;

    /// <summary>Gets where it is declared.</summary>
    internal CssPlace Place { get; } = place;
}
