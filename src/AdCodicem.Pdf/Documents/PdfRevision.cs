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
    private readonly PdfDocument _document;
    private readonly long _newest;

    internal PdfRevision(
        PdfDocument document,
        int index,
        long? end,
        long? markerEnd,
        long? startXRef,
        IReadOnlyList<PdfXRefSection> sections,
        PdfDictionary? trailer,
        long newest)
    {
        _document = document;
        _newest = newest;
        Index = index;
        End = end;
        MarkerEnd = markerEnd;
        StartXRef = startXRef;
        Sections = sections;
        Trailer = trailer;
    }

    /// <summary>Gets the document the revision is one of.</summary>
    internal PdfDocument Document => _document;

    /// <summary>Gets the revision's place in the history, counted from 0, the original file's.</summary>
    public int Index { get; }

    /// <summary>
    /// Gets where the revision ends, a position in the file: just past the <c>%%EOF</c> marker that follows its last-written
    /// section and the white space after it — its line end, and any blank lines or spaces a writer left, as far as the
    /// 1,024 bytes read past that section reach —; or, where no marker
    /// stands between, where another save's first bytes start — a section's <c>xref</c> keyword, an object's header —, as
    /// Word writes an update's table and then an empty one. Null when neither follows that section closely enough, which
    /// <see cref="Diagnostics.PdfDiagnosticCodes.RevisionEndNotFound"/> reports; and, unreported, when that section is
    /// missing, was read without its trailer, or had its trailer cut by one of the reader's limits.
    /// </summary>
    public long? End { get; }

    /// <summary>
    /// Gets where the revision's <c>%%EOF</c> marker itself ends, before the white space <see cref="End"/> takes in — or,
    /// where the next save's bytes end the revision, <see cref="End"/> —; null with <see cref="End"/>. Bytes covered up to
    /// any position from here to <see cref="End"/> cover the whole revision: DocuSign's seal stops right past the marker,
    /// GPO's past its line feed (M04, the signatures' coverage).
    /// </summary>
    internal long? MarkerEnd { get; }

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

    /// <summary>Opens the document as it was at this revision, read-only.</summary>
    /// <returns>
    /// A <see cref="PdfDocument"/> whose <see cref="PdfDocument.IsReadOnly"/> is true, read from the document's source cut at
    /// <see cref="End"/>, with the options the document was opened with; the caller disposes of it.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The view is opened as any document is — its chain read from the <c>startxref</c> in the revision's tail, or from its
    /// newest section where the tail holds none of its own, its index rebuilt where that section's start is unknown too, its
    /// objects read lazily —, over the bytes up to the revision's end: nothing
    /// past it is read, and the view's index is exactly this revision's, its own sections and the earlier ones. An encrypted
    /// view opens, its <see cref="PdfDocument.IsEncrypted"/> true, whatever the options say of encryption.
    /// </para>
    /// <para>
    /// The view shares the document's source and does not own it: disposing of the view leaves the document as it was, and
    /// once the document is disposed of, every read of the view that reaches the file throws
    /// <see cref="ObjectDisposedException"/>; what the view had already read stays readable. Its own
    /// <see cref="PdfDocument.Diagnostics"/> record its reading.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The revision's end is unknown (<see cref="End"/> is null).</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="Diagnostics.PdfFormatException">No PDF object could be found in the revision's bytes.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Opening reached one of the document's reader limits, and the document was opened to throw on one.
    /// </exception>
    public PdfDocument Open() => OpenUnder(default);

    /// <summary>Opens the view as <see cref="Open()"/> does, under the token and reporter of the operation that opens it.</summary>
    internal PdfDocument OpenUnder(IO.OperationMonitor monitor)
    {
        var end = End ?? throw new InvalidOperationException($"Revision {Index} cannot be opened: its end is unknown.");
        // Without a startxref of its own, the view reads its chain from its newest section, or rebuilds its index where that
        // section's start is unknown: the startxref its tail holds is an older revision's (#721).
        var startXRef = StartXRef is not null ? -1 : _newest >= 0 ? _newest : IO.PdfFileReader.RebuildIndex;
        return _document.OpenRevision(end, startXRef, monitor);
    }

    /// <summary>
    /// Opens the newest revision's view whatever its end: where no <c>%%EOF</c> ends it, the view reads the document's source
    /// whole, the chain read from the same <c>startxref</c> the document was opened through (the change classification).
    /// </summary>
    internal PdfDocument OpenNewestUnder(IO.OperationMonitor monitor) =>
        _document.OpenRevision(End ?? _document.Reader.Source.Length, StartXRef is null ? _newest : -1, monitor);

    /// <summary>Writes the revision's bytes — the document's first <see cref="End"/> bytes — to <paramref name="destination"/>, verbatim.</summary>
    /// <param name="destination">Where the bytes are written, from its current position.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The revision's end is unknown (<see cref="End"/> is null).</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="IOException">The document's source ended before the revision's end, or the destination failed.</exception>
    public void CopyTo(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var end = End ?? throw new InvalidOperationException($"Revision {Index} cannot be copied: its end is unknown.");
        _document.CopyPrefix(end, destination);
    }
}
