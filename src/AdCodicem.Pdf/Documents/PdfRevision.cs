using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <inheritdoc cref="IPdfRevision"/>
public sealed class PdfRevision : IPdfRevision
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

    /// <inheritdoc/>
    public int Index { get; }

    /// <inheritdoc/>
    public long? End { get; }

    /// <summary>
    /// Gets where the revision's <c>%%EOF</c> marker itself ends, before the white space <see cref="End"/> takes in — or,
    /// where the next save's bytes end the revision, <see cref="End"/> —; null with <see cref="End"/>. Bytes covered up to
    /// any position from here to <see cref="End"/> cover the whole revision: DocuSign's seal stops right past the marker,
    /// GPO's past its line feed (M04, the signatures' coverage).
    /// </summary>
    internal long? MarkerEnd { get; }

    /// <inheritdoc/>
    public long? StartXRef { get; }

    /// <inheritdoc/>
    public IReadOnlyList<PdfXRefSection> Sections { get; }

    /// <inheritdoc/>
    public PdfDictionary? Trailer { get; }

    /// <inheritdoc cref="IPdfRevision.Open"/>
    public PdfDocument Open() => OpenUnder(default);

    IPdfDocument IPdfRevision.Open() => Open();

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

    /// <inheritdoc/>
    public void CopyTo(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var end = End ?? throw new InvalidOperationException($"Revision {Index} cannot be copied: its end is unknown.");
        _document.CopyPrefix(end, destination);
    }
}
