using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One revision of a document: what one save wrote — the original file, or an incremental update appended to it
/// (<see cref="PdfDocument.GetRevisions"/>).
/// </summary>
/// <remarks>
/// A revision is described by its cross-reference sections. A hybrid file's table and the stream its <c>/XRefStm</c> names
/// are one section; a linearized file's first-page section and its main section, which the first names through a
/// <c>/Prev</c> written past it, are one revision; an update whose section indexes nothing is a revision that changes
/// nothing.
/// </remarks>
public sealed class PdfRevision
{
    internal PdfRevision(int index, long? end, long? startXRef, IReadOnlyList<PdfXRefSection> sections, PdfDictionary? trailer)
    {
        Index = index;
        End = end;
        StartXRef = startXRef;
        Sections = sections;
        Trailer = trailer;
    }

    /// <summary>Gets the revision's place in the history, counted from 0, the original file's.</summary>
    public int Index { get; }

    /// <summary>
    /// Gets where the revision ends, a position in the file: just past the <c>%%EOF</c> marker that follows its last-written
    /// section, with the line end after it when there is one — a line feed, a carriage return, or both —; or, where no marker
    /// stands between, where another save's first bytes start — a section's <c>xref</c> keyword, an object's header —, as
    /// Word writes an update's table and then an empty one. Null when neither follows that section closely enough, which
    /// <see cref="Diagnostics.PdfDiagnosticCodes.RevisionEndNotFound"/> reports; and, unreported, when that section is
    /// missing, was read without its trailer, or had its trailer cut by one of the reader's limits.
    /// </summary>
    public long? End { get; }

    /// <summary>
    /// Gets the offset the <c>startxref</c> keyword before the revision's end gives, as written — an offset counted from the
    /// header, which may name its newest section a few bytes off —; null when none was read there, when what follows it is
    /// no integer a long holds, and when the end is not found.
    /// </summary>
    public long? StartXRef { get; }

    /// <summary>Gets the revision's cross-reference sections, newest first, as the chain read them.</summary>
    public IReadOnlyList<PdfXRefSection> Sections { get; }

    /// <summary>
    /// Gets the trailer of the revision's newest section — a cross-reference stream's dictionary —, read-only; null when that
    /// section is missing, or when the history was reconstructed from a rebuilt index (<see cref="PdfRevisionHistory.IsReliable"/>).
    /// </summary>
    public PdfDictionary? Trailer { get; }
}
