namespace AdCodicem.Pdf.Html.Style;

/// <summary>The computed value of a custom property: what its name stands for.</summary>
/// <param name="Text">The text.</param>
/// <param name="Weight">How many tokens it has, a long one counting for several.</param>
/// <param name="Base">
/// What the addresses in it are relative to, for one registered with a type, which are resolved where they are declared (CSS Properties and Values 1, section
/// 2.4); null for any other, which are where the variable is used. It is lost where the variable is not the whole of a value.
/// </param>
internal sealed record CustomPropertyValue(string Text, int Weight, string? Base = null);
