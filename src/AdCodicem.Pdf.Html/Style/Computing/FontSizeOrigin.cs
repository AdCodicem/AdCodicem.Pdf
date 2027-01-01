namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Where the size of a font comes from, which an element inherits with it: unless it is a length, it is smaller in the font of code, <c>monospace</c> alone, as
/// every browser has it.
/// </summary>
internal closed record FontSizeOrigin;

/// <summary>A length, or a share of one: every font has it.</summary>
internal sealed record LengthOrigin : FontSizeOrigin
{
    /// <summary>Gets the one there is.</summary>
    internal static LengthOrigin Instance { get; } = new();
}

/// <summary>A share of a size a keyword names.</summary>
internal sealed record ShareOrigin : FontSizeOrigin
{
    /// <summary>Gets the one there is.</summary>
    internal static ShareOrigin Instance { get; } = new();
}

/// <summary>A keyword.</summary>
/// <param name="Size">The keyword, <c>medium</c> for one.</param>
internal sealed record KeywordOrigin(Keyword Size) : FontSizeOrigin
{
    /// <summary>Gets that of the initial size.</summary>
    internal static KeywordOrigin Medium { get; } = new(Keyword.Medium);
}
