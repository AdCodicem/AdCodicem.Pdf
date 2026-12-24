using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>One object number's change in a document's change set: what the writer writes under that number (ADR 59).</summary>
/// <param name="Id">
/// The number and the generation the change is written under: the caller's own for <see cref="PdfChangeKind.Changed"/> and
/// <see cref="PdfChangeKind.Removed"/>, generation 0 for <see cref="PdfChangeKind.Added"/>.
/// </param>
/// <param name="Kind">What the change does.</param>
/// <param name="Value">The object's new value; null for <see cref="PdfChangeKind.Removed"/>.</param>
internal readonly record struct PdfChange(PdfObjectId Id, PdfChangeKind Kind, PdfObject? Value = null);
