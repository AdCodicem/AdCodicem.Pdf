namespace AdCodicem.Pdf.Documents;

/// <summary>A field each page fills.</summary>
/// <param name="Field">The field.</param>
/// <param name="Position">Where its opening brace stands in the text as written, counted from 0.</param>
internal sealed record StampTextFieldPart(StampTextField Field, int Position) : StampTextPart;
