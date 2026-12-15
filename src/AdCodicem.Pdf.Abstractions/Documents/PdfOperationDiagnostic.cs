using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A diagnostic an operation on existing documents raised, carried into its <see cref="PdfOperationReport"/>: one the reader
/// raised while it read a part, or one the writer raised — the version written raised, for one.
/// </summary>
/// <param name="Diagnostic">The diagnostic, as the reader or the writer raised it.</param>
/// <param name="Part">
/// The part of an assembly whose reading raised it, by its index in the plan, or null for one the writer raised or one raised
/// outside an assembly. A document given as several parts has its diagnostics carried under the first.
/// </param>
public sealed record PdfOperationDiagnostic(PdfDiagnostic Diagnostic, int? Part = null);
