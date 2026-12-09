using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Sets the objects a later revision defines against their definitions in an earlier one (M04 slice 4,
/// <see cref="PdfRevisionHistory.Compare"/>).
/// </summary>
/// <remarks>
/// Each revision is opened as its read-only view, which reads its own index from its own sections: an object number whose
/// entry is the same in both — the same place in the file, or the same place in an object stream no later revision
/// rewrote — is one no revision between them defined, and is not read. Every other number the newer index holds is read
/// in both views and compared (<see cref="PdfObjectComparer"/>), one unit of the stage each, the token checked before each;
/// what the views read is let go once the comparison returns.
/// </remarks>
internal static class RevisionComparer
{
    private static readonly PdfName ObjectStreamType = PdfName.Get("ObjStm");

    /// <summary>Compares <paramref name="older"/> with <paramref name="newer"/> under <paramref name="monitor"/>.</summary>
    public static PdfRevisionDiff Compare(PdfRevision older, PdfRevision newer, ref OperationMonitor monitor)
    {
        using var olderView = older.OpenUnder(monitor);
        monitor.CountOn(olderView.Reader.LastOperationChecks);
        using var newerView = newer.OpenUnder(monitor);
        monitor.CountOn(newerView.Reader.LastOperationChecks);
        // The white space after the older revision's %%EOF holds no object of it: an object found there is a later save's.
        return Compare(older.Document, olderView, older.MarkerEnd, newerView, olderBytesAreOlder: true, ref monitor);
    }

    /// <summary>
    /// Compares the views of two revisions already open, <paramref name="olderView"/>'s bytes ending at <paramref name="olderEnd"/>,
    /// under <paramref name="monitor"/>, the guards they reach reported in <paramref name="document"/>'s diagnostics.
    /// </summary>
    /// <param name="document">The document both revisions belong to.</param>
    /// <param name="olderView">The older revision's view.</param>
    /// <param name="olderEnd">
    /// Where the older revision's bytes end — past its <c>%%EOF</c> marker, without the white space after it —, or null where
    /// it is unknown.
    /// </param>
    /// <param name="newerView">The newer revision's view.</param>
    /// <param name="olderBytesAreOlder">
    /// Whether an object the older view does not define, but whose bytes lie before <paramref name="olderEnd"/>, belongs to
    /// the older revision and is not added — Word's layout, for <see cref="PdfRevisionHistory.Compare"/> —; false for the
    /// change classification, which calls added whatever the signed revision does not define, so that a later section that
    /// gives back an entry to bytes the signed revision had freed is seen.
    /// </param>
    /// <param name="monitor">The operation's token and reporter.</param>
    /// <param name="budget">What a validation's content rules may still decode (<see cref="PdfObjectComparer.Compare"/>); null outside one.</param>
    public static PdfRevisionDiff Compare(
        PdfDocument document,
        PdfDocument olderView,
        long? olderEnd,
        PdfDocument newerView,
        bool olderBytesAreOlder,
        ref OperationMonitor monitor,
        ContentBudget? budget = null)
    {
        var decodingLimits = new PdfDiagnostics();
        var olderIndex = olderView.Reader.Index;
        var newerIndex = newerView.Reader.Index;
        var redefined = new List<int>();
        var released = new List<int>();
        List<int>? placedBefore = null;

        foreach (var (number, entry) in newerIndex)
        {
            if (number <= 0)
            {
                continue;
            }

            var had = olderIndex.TryGet(number, out var before) && before.Kind != XRefEntryKind.Free;

            if (entry.Kind == XRefEntryKind.Free)
            {
                if (had)
                {
                    released.Add(number);
                }

                continue;
            }

            // An object the older view does not index but whose bytes lie inside the older revision was written by a save no
            // later than it: Word writes a revision's cross-reference stream, then its tables, the stream named only by the
            // next revision's /XRefStm, so that the older revision read alone does not see what it wrote. Where its row places it
            // there, the object is read once the index is walked, so that its entry gives where its header was found: a row a
            // few bytes early, the object written past the older revision's marker, does not make it the older revision's; nor
            // does a row in the white space after the marker, which the reader reads through to the header.
            if (!had && olderBytesAreOlder && PlaceOf(newerView.Reader, newerIndex, entry) is >= 0 and var place && place < olderEnd)
            {
                (placedBefore ??= []).Add(number);
                continue;
            }

            if (!had || !SamePlace(olderView.Reader, olderIndex, before, newerView.Reader, newerIndex, entry))
            {
                redefined.Add(number);
            }
        }

        foreach (var number in placedBefore ?? [])
        {
            if (!FoundBefore(newerView, newerIndex, number, olderEnd))
            {
                redefined.Add(number);
            }
        }

        redefined.Sort();
        released.Sort();
        var total = redefined.Count + released.Count;
        monitor.Start(PdfProgressStage.Comparing, total);
        var freed = new List<PdfObjectId>();
        var added = new List<PdfObjectId>();
        var changed = new List<PdfObjectId>();
        var unchanged = new List<PdfObjectId>();

        for (var done = 0; done < redefined.Count; done++)
        {
            monitor.Advance(done);
            var number = redefined[done];
            _ = newerIndex.TryGet(number, out var entry);
            var id = new PdfObjectId(number, entry.Generation);
            var value = newerView.GetObject(number);
            var had = olderIndex.TryGet(number, out var before) && before.Kind != XRefEntryKind.Free;
            var previous = had ? olderView.GetObject(number) : null;

            // A container is compared by what it holds: one the newer revision puts in an object's place frees that object,
            // and an object put in a container's place is added.
            if (IsContainer(value))
            {
                if (previous is not null && !IsContainer(previous))
                {
                    freed.Add(new PdfObjectId(number, before.Generation));
                }

                continue;
            }

            if (previous is null || IsContainer(previous))
            {
                added.Add(id);
                continue;
            }

            // Each view recovers its own index: a row off by a few bytes in one, found where the object is in the other, or a
            // rebuild in one alone, places one object at two offsets until it is read. Read, each entry gives where its header
            // was found: the same place is no redefinition.
            if (olderIndex.TryGet(number, out var olderRead) && newerIndex.TryGet(number, out var newerRead) &&
                SamePlace(olderView.Reader, olderIndex, olderRead, newerView.Reader, newerIndex, newerRead))
            {
                continue;
            }

            var comparison = before.Generation != entry.Generation ? PdfObjectComparison.Different : PdfObjectComparer.Compare(previous, value, decodingLimits, budget);
            (comparison == PdfObjectComparison.Different ? changed : unchanged).Add(id);
        }

        for (var done = 0; done < released.Count; done++)
        {
            monitor.Advance(redefined.Count + done);
            var number = released[done];
            _ = olderIndex.TryGet(number, out var before);

            if (!IsContainer(olderView.GetObject(number)))
            {
                freed.Add(new PdfObjectId(number, before.Generation));
            }
        }

        monitor.End(total);
        freed.Sort(static (a, b) => a.Number.CompareTo(b.Number));

        // A guard the views reached is reported where the document records its reading, under its own code: a comparison
        // it cut is the guard's, whose report names the limit that lifts it.
        ReportLimits(olderView.Diagnostics, document);
        ReportLimits(newerView.Diagnostics, document);
        ReportLimits(decodingLimits, document);
        return new PdfRevisionDiff(added.AsReadOnly(), changed.AsReadOnly(), unchanged.AsReadOnly(), freed.AsReadOnly());
    }

    /// <summary>
    /// Tells whether two entries place an object at the same place: the same byte of the file, or the same index of an object
    /// stream that is itself at the same place in both.
    /// </summary>
    private static bool SamePlace(
        PdfFileReader olderReader, PdfXRefTable olderIndex, XRefEntry before, PdfFileReader newerReader, PdfXRefTable newerIndex, XRefEntry entry)
    {
        if (before.Kind != entry.Kind || before.Generation != entry.Generation)
        {
            return false;
        }

        if (entry.Kind == XRefEntryKind.Regular)
        {
            return olderReader.PositionOf(before) == newerReader.PositionOf(entry);
        }

        // An object stream is never inside another: its own entry is a regular one, compared once.
        return before.ObjectStreamNumber == entry.ObjectStreamNumber && before.IndexInObjectStream == entry.IndexInObjectStream &&
            olderIndex.TryGet(before.ObjectStreamNumber, out var olderStream) && newerIndex.TryGet(entry.ObjectStreamNumber, out var newerStream) &&
            olderStream.Kind == XRefEntryKind.Regular && newerStream.Kind == XRefEntryKind.Regular &&
            olderReader.PositionOf(olderStream) == newerReader.PositionOf(newerStream);
    }

    /// <summary>Records in <paramref name="document"/>'s diagnostics the guards <paramref name="reports"/> hold that it does not hold already.</summary>
    internal static void ReportLimits(PdfDiagnostics reports, PdfDocument document)
    {
        foreach (var report in reports)
        {
            if (report.Code.StartsWith("limit.", StringComparison.Ordinal) && !document.Diagnostics.Contains(report))
            {
                document.Diagnostics.Record(report.Severity, report.Code, report.Message, report.Position);
            }
        }
    }

    /// <summary>
    /// Tells whether the object <paramref name="number"/>, whose row places it before <paramref name="olderEnd"/> in
    /// <paramref name="newerView"/>, lies there once read: the load relocates an entry whose row is off by a few bytes, and the
    /// object stream that holds a member, and the place its header was found at is what is judged.
    /// </summary>
    private static bool FoundBefore(PdfDocument newerView, PdfXRefTable newerIndex, int number, long? olderEnd)
    {
        _ = newerView.GetObject(number);
        return newerIndex.TryGet(number, out var read) && read.Kind != XRefEntryKind.Free &&
            PlaceOf(newerView.Reader, newerIndex, read) is >= 0 and var found && found < olderEnd;
    }

    /// <summary>
    /// Gives where an in-use entry places its object in the file: its own offset, or that of the object stream holding it;
    /// −1 where the stream's own entry places it nowhere.
    /// </summary>
    private static long PlaceOf(PdfFileReader reader, PdfXRefTable index, XRefEntry entry) =>
        entry.Kind == XRefEntryKind.Regular ? reader.PositionOf(entry)
        : index.TryGet(entry.ObjectStreamNumber, out var stream) && stream.Kind == XRefEntryKind.Regular ? reader.PositionOf(stream) : -1;

    /// <summary>Tells whether <paramref name="value"/> is an object stream or a cross-reference stream, a container compared by its objects.</summary>
    internal static bool IsContainer(PdfObject value) =>
        value is PdfStream stream && (stream.Dictionary.IsOfType(ObjectStreamType) || stream.Dictionary.IsOfType(PdfName.XRef));
}
