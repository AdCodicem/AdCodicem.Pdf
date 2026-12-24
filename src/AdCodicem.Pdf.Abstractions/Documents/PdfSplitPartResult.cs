namespace AdCodicem.Pdf.Documents;

/// <summary>What the write of one part of a split did (<see cref="PdfSplitResult.Parts"/>).</summary>
/// <param name="Part">The part, as the plan gave it.</param>
/// <param name="BytesWritten">The length of the document written, in bytes.</param>
/// <param name="Report">
/// What the part lost or changed beyond what was asked, and the diagnostics reading the document and writing the part raised: a
/// diagnostic of the document that several parts would meet is under the first that met it. Of the bookmarks, the named
/// destinations and the form fields the part does not hold, the first ten of each code have an entry, and one more counts the
/// others.
/// </param>
public sealed record PdfSplitPartResult(PdfSplitPart Part, long BytesWritten, PdfOperationReport Report);
