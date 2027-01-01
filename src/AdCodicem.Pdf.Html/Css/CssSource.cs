namespace AdCodicem.Pdf.Html.Css;

/// <summary>What a stylesheet's text was taken from, so that what is said of it names the place the author knows.</summary>
/// <param name="Name">The stylesheet's address, or the document's for a <c>style</c> element or attribute.</param>
/// <param name="Line">The line of the text's first character there, from 1.</param>
/// <param name="Column">The column of the text's first character there, from 1.</param>
internal sealed record CssSource(string Name, int Line = 1, int Column = 1);
