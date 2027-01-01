namespace AdCodicem.Pdf.Html.Css;

/// <summary>A stylesheet another imports, whose conditions hold.</summary>
/// <param name="Address">Its address, as it is written.</param>
/// <param name="Layer">The layer its rules are in.</param>
/// <param name="Line">The line of the rule that imports it.</param>
/// <param name="Column">The column of the rule that imports it.</param>
internal sealed record CssImport(string Address, CssLayer Layer, int Line, int Column);
