namespace AdCodicem.Pdf.Documents;

/// <summary>What a change recorded in a document's change set does to its object number (ADR 59).</summary>
internal enum PdfChangeKind
{
    /// <summary>
    /// The number holds a new value, given through <see cref="PdfDocument.SetObject"/>: one the file defines, or one it does
    /// not — a number the caller chose, or one <see cref="PdfDocument.AddObject"/> gave that the caller removed and then set.
    /// </summary>
    Changed,

    /// <summary>The number was given by <see cref="PdfDocument.AddObject"/>: no section of the file defines it.</summary>
    Added,

    /// <summary>
    /// The number was removed through <see cref="PdfDocument.RemoveObject"/>: it reads as null. A number
    /// <see cref="PdfDocument.AddObject"/> gave and the caller then removed is recorded so too, though no section of the file
    /// defines it.
    /// </summary>
    Removed,
}
