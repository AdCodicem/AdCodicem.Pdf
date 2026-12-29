namespace AdCodicem.Pdf.Documents;

/// <summary>Text drawn as it is.</summary>
/// <param name="Text">The text, its braces written once; never empty.</param>
internal sealed record StampTextLiteral(string Text) : StampTextPart;
