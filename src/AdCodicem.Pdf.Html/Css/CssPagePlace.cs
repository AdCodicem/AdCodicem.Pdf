namespace AdCodicem.Pdf.Html.Css;

/// <summary>A place <c>:nth()</c> asks of a page.</summary>
/// <param name="Nth">The places.</param>
/// <param name="Group">The name of the pages whose group it is among, or nothing where it is among the document's, or those of the selector's name.</param>
internal readonly record struct CssPagePlace(CssNth Nth, string Group);
