namespace AdCodicem.Pdf.Metadata;

/// <summary>An item of a language alternative (<c>rdf:Alt</c>): its <c>xml:lang</c>, empty where it has none in scope, and its text.</summary>
/// <param name="Language">The item's language.</param>
/// <param name="Text">The item's text.</param>
internal readonly record struct XmpLanguageItem(string Language, string Text);
