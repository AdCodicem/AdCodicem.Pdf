using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The write guard (M04 slice 9): an incremental update is refused where the revision it writes breaks a permission one of
/// the document's signatures declares, by the same classifier as <see cref="PdfDocument.ClassifyChanges"/>, no second one.
/// </summary>
/// <remarks>
/// <para>
/// Before the save starts, the signatures that close a revision are listed with the history they close it in
/// (<see cref="Before"/>). Once the update has built its revision whole, and before it writes a byte, the file followed by that
/// revision is read as the file the update leaves (<see cref="UpdatedSource"/>), and each signature's changes are classified
/// twice, the signed revision set against the newest one before the update and against that file (<see cref="Judge"/>). A
/// permission a change breaks there that the same object did not already break before the update is the update's: an earlier
/// update's change is held against it only where the file it leaves breaks a permission anew — a metadata change an edit leaves
/// standing alone, say —, and a further forbidden change to an object an earlier update already broke the same permission
/// with is not told apart from it — the signature's verdict is
/// already that. The revision judged is the one written, the objects the update writes of its own included — the metadata a
/// plan brings in step —, and whether a metadata change stands alone is judged over every revision after the signature,
/// one an earlier revision made beside a change the update takes out not standing alone (<see cref="MetadataOrigin"/>).
/// </para>
/// <para>
/// Every update that writes a revision is judged, one with no edits included: a version raised to PDF 2.0 writes the
/// information dictionary and the catalog again (#758); an update with no edit and no version asked copies the file and is
/// not. A message or a report names a signature by its dictionary's object and a change by its object, never by
/// a string of the file, which a field's name is (#757). A signature the classification cannot judge — an encrypted document,
/// a history not reliable, a coverage undecidable — refuses nothing, since an update moves no signed byte, and
/// <see cref="PdfDocument.ClassifyChanges"/> says why it was not judged. Each signature judged costs two classifications, the
/// signed revision's view and the views compared walked twice.
/// </para>
/// </remarks>
internal static class SignatureGuard
{
    /// <summary>
    /// Reads, before an update starts, the signatures that close a revision and the history they close one in: what the
    /// update is judged against; null where there is nothing to judge — an update that copies the file, an encrypted document,
    /// no signature the classification can judge.
    /// </summary>
    /// <remarks>
    /// Run before the save's operation begins, since listing the signatures or the revisions the first time is an operation of
    /// its own; nothing is classified yet — that is the save's, which no reporter can edit the document under. An update with
    /// no edit and a version asked lists them too, though one no later than the file's copies the file: only the save
    /// resolves the version it writes.
    /// </remarks>
    /// <param name="document">The document to update.</param>
    /// <param name="options">The update's options.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    public static Baseline? Before(PdfDocument document, PdfSaveOptions options, ref OperationMonitor monitor)
    {
        // An update with no edit and no version asked copies the file as it is (UpdateWriter), writing no revision; one that
        // raises the version writes the information dictionary and the catalog again, and is judged (#758).
        if (document.IsEncrypted || (document.Changes is not { IsEmpty: false } && options.Version is null))
        {
            return null;
        }

        List<PdfSignatureInfo>? judged = null;

        foreach (var signature in document.GetSignaturesUnder(monitor))
        {
            // A signature closes a revision only in a history that can be relied on (SignatureCoverage.Place).
            if (signature.Revision is not null && signature.Coverage != PdfSignatureCoverage.Undecidable)
            {
                (judged ??= []).Add(signature);
            }
        }

        return judged is null ? null : new Baseline(judged, document.GetRevisionsUnder(monitor));
    }

    /// <summary>
    /// Classifies each signature of <paramref name="baseline"/> twice, the revision it closes set against the document's newest
    /// one and against the file followed by <paramref name="revision"/>, and gives those whose permissions the revision breaks,
    /// each with the changes that break one the same object broke none of before: empty where it breaks none.
    /// </summary>
    /// <remarks>
    /// Each signed revision is opened from the history read before the update, never from the history of the file written:
    /// an update whose index was repaired writes a whole section with no <c>/Prev</c>, and the file it leaves then reads as one
    /// revision, in which no signature closes one.
    /// </remarks>
    /// <param name="document">The document updated.</param>
    /// <param name="baseline">What <see cref="Before"/> read.</param>
    /// <param name="revision">The revision's bytes, as they will follow the file's, which the guard does not own.</param>
    /// <param name="monitor">The save's token and reporter.</param>
    public static IReadOnlyList<PdfSignatureChanges> Judge(PdfDocument document, Baseline baseline, PdfFileSource revision, ref OperationMonitor monitor)
    {
        // Read as any file is, read-only, under the document's options: what the update writes is what is judged.
        using var updated = PdfDocument.Open(
            new UpdatedSource(document.Reader.Source, revision),
            document.Options with { ThrowOnEncrypted = false },
            ownsSource: false,
            monitor,
            parent: document);
        monitor.CountOn(updated.Reader.LastOperationChecks);
        var history = baseline.History;
        List<PdfSignatureChanges>? broken = null;

        foreach (var signature in baseline.Signatures)
        {
            var signed = history.Revisions[signature.Revision!.Value];
            using var older = signed.OpenUnder(monitor);
            monitor.CountOn(older.Reader.LastOperationChecks);
            var before = signed.Index == history.Revisions.Count - 1 ? null : Classify(document, signature, older, signed.End, history, ref monitor);
            var diff = RevisionComparer.Compare(document, older, signed.End, updated, olderBytesAreOlder: false, ref monitor);
            var after = ChangeClassifier.Classify(signature, older, updated, diff, ref monitor, new MetadataOrigin(document, history, ofUpdate: true));
            RevisionComparer.ReportLimits(older.Diagnostics, document);
            var added = NewlyBroken(before, after);

            if (added.Count > 0)
            {
                (broken ??= []).Add(new PdfSignatureChanges(signature, PdfChangeVerdict.ForbiddenChanges, added.AsReadOnly())
                {
                    // The bound reached before the update can only add to what was broken already, and so take nothing from
                    // what the update breaks: only the bound reached after it can make a change read as newly broken.
                    NameBoundReached = after.NameBoundReached,
                });
            }
        }

        // A guard the file read with the revision reached is the document's report, as a comparison's is.
        RevisionComparer.ReportLimits(updated.Diagnostics, document);
        return broken ?? [];
    }

    /// <summary>
    /// Classifies the changes the newest revision of <paramref name="history"/> makes after <paramref name="older"/>, the
    /// view of the revision <paramref name="signature"/> closes, ending at <paramref name="end"/>: what the update is set against.
    /// </summary>
    private static PdfSignatureChanges Classify(
        PdfDocument document, PdfSignatureInfo signature, PdfDocument older, long? end, PdfRevisionHistory history, ref OperationMonitor monitor)
    {
        using var newer = history.Revisions[^1].OpenNewestUnder(monitor);
        monitor.CountOn(newer.Reader.LastOperationChecks);
        var diff = RevisionComparer.Compare(document, older, end, newer, olderBytesAreOlder: false, ref monitor);
        var changes = ChangeClassifier.Classify(signature, older, newer, diff, ref monitor, new MetadataOrigin(document, history, ofUpdate: false));
        RevisionComparer.ReportLimits(newer.Diagnostics, document);
        return changes;
    }

    /// <summary>
    /// Refuses the update where <paramref name="broken"/> holds a signature and <see cref="PdfSaveOptions.Signatures"/>
    /// does not allow it; otherwise records each permission it breaks in <paramref name="diagnostics"/> as a
    /// <see cref="PdfDiagnosticCode.WriteSignatureInvalidated"/> report, once a signature and permission.
    /// </summary>
    /// <param name="broken">What <see cref="Judge"/> gave.</param>
    /// <param name="options">The save's options.</param>
    /// <param name="diagnostics">The save's reports.</param>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The update breaks a signature's permission and <see cref="PdfSaveOptions.Signatures"/> does not allow it.
    /// </exception>
    public static void Refuse(IReadOnlyList<PdfSignatureChanges> broken, PdfSaveOptions options, PdfDiagnostics diagnostics)
    {
        if (broken.Count == 0)
        {
            return;
        }

        if (options.Signatures != PdfSignaturePolicy.AllowInvalidatingSignatures)
        {
            var signature = broken[0].Signature;
            var change = broken[0].Changes[0];
            var permission = change.BrokenPermission!.Value;
            var message = string.Create(
                CultureInfo.InvariantCulture,
                $"The update breaks {Describe(signature, change)} (signatures whose permissions it breaks: {broken.Count}): leave the change out, or set PdfSignaturePolicy.AllowInvalidatingSignatures to write it all the same.{(Noted(broken) ? BoundNote : string.Empty)}");
            throw signature.FieldName is { } field
                ? new PdfSignatureInvalidationException(message, field, permission)
                : new PdfSignatureInvalidationException(message, permission);
        }

        foreach (var judged in broken)
        {
            var reported = new HashSet<PdfSignaturePermissionKind>();

            foreach (var change in judged.Changes)
            {
                if (reported.Add(change.BrokenPermission!.Value))
                {
                    diagnostics.Add(
                        PdfDiagnosticSeverity.ConformanceLoss,
                        PdfDiagnosticCode.WriteSignatureInvalidated,
                        $"The update broke {Describe(judged.Signature, change)}, as PdfSignaturePolicy.AllowInvalidatingSignatures allowed.{(judged.NameBoundReached && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock ? BoundNote : string.Empty)}");
                }
            }
        }
    }

    /// <summary>
    /// Gives the changes of <paramref name="after"/> that break a permission the same object did not break in
    /// <paramref name="before"/> — none where the signature closes the newest revision —: the update's own, in number order.
    /// </summary>
    internal static List<PdfObjectChange> NewlyBroken(PdfSignatureChanges? before, PdfSignatureChanges after)
    {
        var known = new HashSet<(PdfObjectId, PdfSignaturePermissionKind)>();

        foreach (var change in before?.Changes ?? [])
        {
            if (change.BrokenPermission is { } permission)
            {
                known.Add((change.Id, permission));
            }
        }

        var added = new List<PdfObjectChange>();

        foreach (var change in after.Changes)
        {
            if (change.BrokenPermission is { } permission && !known.Contains((change.Id, permission)))
            {
                added.Add(change);
            }
        }

        return added;
    }

    /// <summary>
    /// Describes the permission <paramref name="change"/> breaks, the signature that declares it, and the change, by objects:
    /// a field's name is a string of the file, which a message never quotes (#757); <see cref="PdfSignatureInvalidationException.FieldName"/>
    /// and <see cref="PdfObjectChange.FieldName"/> give it.
    /// </summary>
    private static string Describe(PdfSignatureInfo signature, PdfObjectChange change)
    {
        var permission = change.BrokenPermission == PdfSignaturePermissionKind.FieldLock ? "field lock" : "DocMDP permission";
        var owner = signature.Id is { } id ? $"the signature dictionary {id}" : "a signature written direct";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"the {permission} of {owner}: object {change.Id} {(change.Kind == PdfObjectChangeKind.Freed ? "freed" : change.Kind == PdfObjectChangeKind.Added ? "added" : "defined again")}, a change of class {change.Class}{(change.HasFieldName ? " to a form field" : string.Empty)}");
    }

    /// <summary>
    /// What a refusal or a report adds where the lock check after the update reached its bound and a field lock reads as
    /// broken: the two classifications spend it over different changes, so that a field the update never touched may read
    /// as broken by it (#775).
    /// </summary>
    private const string BoundNote = " The names the field lock check made reached PdfReaderLimits.MaxObjectLength, and the changed fields past it were taken as locked, this update's or not: raise it to judge them.";

    /// <summary>Tells whether a field lock of <paramref name="broken"/> reads as broken past the lock check's bound.</summary>
    private static bool Noted(IReadOnlyList<PdfSignatureChanges> broken)
    {
        foreach (var judged in broken)
        {
            if (judged.NameBoundReached)
            {
                foreach (var change in judged.Changes)
                {
                    if (change.BrokenPermission == PdfSignaturePermissionKind.FieldLock)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>What <see cref="Before"/> read: each signature the classification can judge, and the history each closes a revision in.</summary>
    /// <param name="Signatures">The signatures that close a revision, their coverage decidable.</param>
    /// <param name="History">The document's revision history before the update, reliable.</param>
    internal sealed record Baseline(IReadOnlyList<PdfSignatureInfo> Signatures, PdfRevisionHistory History);

    /// <summary>
    /// The guard of one update: what it is judged against, whether the update stops once judged — the check
    /// <see cref="PdfDocument.WouldBreakSignatures"/> makes, writing nothing —, and what the judgment gave.
    /// </summary>
    /// <param name="Baseline">What <see cref="Before"/> read.</param>
    /// <param name="JudgeOnly">Whether the update stops once its revision is judged, giving the stream nothing.</param>
    internal sealed record Run(Baseline Baseline, bool JudgeOnly)
    {
        /// <summary>Gets or sets what <see cref="Judge"/> gave; empty until it ran.</summary>
        public IReadOnlyList<PdfSignatureChanges> Broken { get; set; } = [];
    }
}
