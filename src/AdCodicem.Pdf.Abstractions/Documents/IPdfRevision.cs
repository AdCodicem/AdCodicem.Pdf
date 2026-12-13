using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One revision of a document: what one save wrote — the original file, or an incremental update appended to it
/// (<see cref="IPdfDocument.GetRevisions"/>).
/// </summary>
/// <remarks>
/// A revision is described by its cross-reference sections. A hybrid file's table and the stream its <c>/XRefStm</c> names
/// are one section; a linearized file's first-page section and its main section, which the first names through a
/// <c>/Prev</c> written past it, are one revision; an update whose section indexes nothing is a revision that changes
/// nothing.
/// </remarks>
public interface IPdfRevision
{
    /// <summary>Gets the revision's place in the history, counted from 0, the original file's.</summary>
    int Index { get; }

    /// <summary>
    /// Gets where the revision ends, a position in the file: just past the <c>%%EOF</c> marker that follows its last-written
    /// section and the white space after it — its line end, and any blank lines or spaces a writer left, as far as the
    /// 1,024 bytes read past that section reach —; or, where no marker
    /// stands between, where another save's first bytes start — a section's <c>xref</c> keyword, an object's header —, as
    /// Word writes an update's table and then an empty one. Null when neither follows that section closely enough, which
    /// <see cref="Diagnostics.PdfDiagnosticCodes.RevisionEndNotFound"/> reports; and, unreported, when that section is
    /// missing, was read without its trailer, or had its trailer cut by one of the reader's limits.
    /// </summary>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "End is where the revision ends in the file, as the revision has named it since M04; a Visual Basic caller escapes it as [End].")]
    long? End { get; }

    /// <summary>
    /// Gets the offset the <c>startxref</c> keyword before the revision's end gives, as written — an offset counted from the
    /// header, which may name its newest section a few bytes off —; null when none was read there, when what follows it is
    /// no integer a long holds, and when the end is not found.
    /// </summary>
    long? StartXRef { get; }

    /// <summary>Gets the revision's cross-reference sections, newest first, as the chain read them.</summary>
    IReadOnlyList<PdfXRefSection> Sections { get; }

    /// <summary>
    /// Gets the trailer of the revision's newest section — a cross-reference stream's dictionary —, read-only; null when that
    /// section is missing, or when the history was reconstructed from a rebuilt index (<see cref="IPdfRevisionHistory.IsReliable"/>).
    /// </summary>
    PdfDictionary? Trailer { get; }

    /// <summary>Opens the document as it was at this revision, read-only.</summary>
    /// <returns>
    /// A <see cref="IPdfDocument"/> whose <see cref="IPdfDocument.IsReadOnly"/> is true, read from the document's source cut at
    /// <see cref="End"/>, with the options the document was opened with; the caller disposes of it.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The view is opened as any document is — its chain read from the <c>startxref</c> in the revision's tail, or from its
    /// newest section where the tail holds none of its own, its index rebuilt where that section's start is unknown too, its
    /// objects read lazily —, over the bytes up to the revision's end: nothing
    /// past it is read, and the view's index is exactly this revision's, its own sections and the earlier ones. An encrypted
    /// view opens, its <see cref="IPdfDocument.IsEncrypted"/> true, whatever the options say of encryption.
    /// </para>
    /// <para>
    /// The view shares the document's source and does not own it: disposing of the view leaves the document as it was, and
    /// once the document is disposed of, every read of the view that reaches the file throws
    /// <see cref="ObjectDisposedException"/>; what the view had already read stays readable. Its own
    /// <see cref="IPdfDocument.Diagnostics"/> record its reading.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The revision's end is unknown (<see cref="End"/> is null).</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="Diagnostics.PdfFormatException">No PDF object could be found in the revision's bytes.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Opening reached one of the document's reader limits, and the document was opened to throw on one.
    /// </exception>
    IPdfDocument Open();

    /// <summary>Writes the revision's bytes — the document's first <see cref="End"/> bytes — to <paramref name="destination"/>, verbatim.</summary>
    /// <param name="destination">Where the bytes are written, from its current position.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The revision's end is unknown (<see cref="End"/> is null).</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="IOException">The document's source ended before the revision's end, or the destination failed.</exception>
    void CopyTo(Stream destination);
}
