using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One entry of a <see cref="PdfOperationReport"/>: what an operation on an existing document carried differently, dropped
/// or could not carry, where, and why.
/// </summary>
/// <param name="Code">The entry's code, one of <see cref="PdfOperationCode"/>: stable from the first stable release.</param>
/// <param name="Message">What happened, in English, for a person to read; its wording may change between releases.</param>
/// <param name="PageIndex">
/// The page the entry concerns, by its index in the document before the operation, or null. Page edits a save writes
/// together each count from the pages as the one that made the entry found them. For a mark, the index in the document as saved. For an image made a page, whose file has no
/// page: the index of its page in the document an assembly writes, or the one <see cref="IPdfPageCollection.InsertImage"/>
/// gave it, which later edits do not move.
/// </param>
/// <param name="ObjectId">The object the entry concerns, as numbered in the document it was read from, or null.</param>
/// <param name="Part">The part of an assembly the entry concerns, by its index in the plan, or null outside an assembly.</param>
public sealed record PdfOperationEntry(PdfOperationCode Code, string Message, PdfPageIndex? PageIndex = null, PdfObjectId? ObjectId = null, int? Part = null);
