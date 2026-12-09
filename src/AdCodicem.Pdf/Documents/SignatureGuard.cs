using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The write guard (M04 slice 9): before an incremental update, the change set is classified as if it were the next revision,
/// against each signature's permissions, by the classifier <see cref="PdfDocument.ClassifyChanges"/> uses — no second one.
/// </summary>
/// <remarks>
/// For each signature that closes a revision, the edits are set against that revision's view: a number the view does not
/// define is added, one it defines is changed — or rewritten unchanged where its value compares the same —, one removed is
/// freed, and a trailer whose <c>/Info</c> the change set took away frees the dictionary it named. The classifier then reads
/// the document itself, whose objects the change set serves, as the newest revision. Only the objects the change set holds
/// are judged — an object it does not touch that an earlier update changed is no business of this save; one it touches is
/// set against the signed revision, an earlier update's change to it counted with the caller's —, and the objects the
/// update writes of its own, the metadata a PDF 2.0 plan moves, are not. A signature the classifier cannot judge — an encrypted
/// document, a history not reliable, a coverage undecidable — is not grounds for refusing: an update moves no signed byte,
/// and <see cref="PdfDocument.ClassifyChanges"/> says why it was not judged.
/// </remarks>
internal static class SignatureGuard
{
    /// <summary>
    /// Gives the signatures whose permissions the change set breaks, each with its classified changes: those whose verdict on
    /// the pending edits is <see cref="PdfChangeVerdict.ForbiddenChanges"/>; empty where the change set is empty.
    /// </summary>
    /// <param name="document">The document whose change set is judged.</param>
    /// <param name="changes">The change set, or null.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    public static IReadOnlyList<PdfSignatureChanges> WouldBreak(PdfDocument document, PdfChangeSet? changes, ref OperationMonitor monitor)
    {
        if (changes is null || changes.IsEmpty || document.IsEncrypted)
        {
            return [];
        }

        // The signatures first, a walk of the form and /Perms — which reads the history's boundaries, kept for the next call —:
        // a document that holds none that closes a revision, as most updated documents do, opens no revision and classifies
        // nothing.
        var signatures = document.GetSignaturesUnder(monitor);

        if (!ClosesARevision(signatures))
        {
            return [];
        }

        // A signature closes a revision only in a history that can be relied on (SignatureCoverage.Place), against a revision
        // whose end it matched: the history read here, the one the listing placed it against, needs no check of its own.
        var history = document.GetRevisionsUnder(monitor);

        List<PdfSignatureChanges>? broken = null;

        foreach (var signature in signatures)
        {
            if (signature.Coverage == PdfSignatureCoverage.Undecidable || signature.Revision is not int closed ||
                closed >= history.Revisions.Count || history.Revisions[closed].End is null)
            {
                continue;
            }

            using var older = history.Revisions[closed].OpenUnder(monitor);
            monitor.CountOn(older.Reader.LastOperationChecks);
            var pending = Pending(changes, older, document);

            if (pending.IsEmpty)
            {
                // A guard the view reached setting the edits against it — an object it cut, read as what the edit holds — is
                // the document's report, as a comparison's is.
                RevisionComparer.ReportLimits(older.Diagnostics, document);
                continue;
            }

            var judged = ChangeClassifier.Classify(signature, older, document, pending, ref monitor);

            // A guard the signed revision's view reached is the document's report, as a comparison's is: what it cut — a
            // catalog, a /Perms — may hide a permission, never silently.
            RevisionComparer.ReportLimits(older.Diagnostics, document);

            if (judged.Verdict == PdfChangeVerdict.ForbiddenChanges)
            {
                (broken ??= []).Add(judged);
            }
        }

        return broken ?? [];
    }

    /// <summary>Tells whether any of <paramref name="signatures"/> closes a revision: the only ones whose permissions an update can break.</summary>
    private static bool ClosesARevision(IReadOnlyList<PdfSignatureInfo> signatures)
    {
        foreach (var signature in signatures)
        {
            if (signature.Revision is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Refuses the update where it breaks a signature's permission and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/>
    /// is not set; otherwise gives each permission it breaks as a <see cref="PdfDiagnosticCodes.WriteSignatureInvalidated"/>
    /// report, to record with the save's.
    /// </summary>
    /// <param name="document">The document saved.</param>
    /// <param name="options">The save's options.</param>
    /// <param name="monitor">The save's token and reporter.</param>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The update breaks a signature's permission and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    public static PdfDiagnostics Check(PdfDocument document, PdfSaveOptions options, ref OperationMonitor monitor)
    {
        var reports = new PdfDiagnostics();
        var broken = WouldBreak(document, document.Changes, ref monitor);

        if (broken.Count == 0)
        {
            return reports;
        }

        if (!options.AllowInvalidatingSignatures)
        {
            var signature = broken[0].Signature;
            var change = FirstBroken(broken[0]);
            throw new PdfSignatureInvalidationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The update breaks {Describe(signature, change)} (signatures whose permissions it breaks: {broken.Count}): leave the change out, or set PdfSaveOptions.AllowInvalidatingSignatures to write it all the same."),
                signature.FieldName,
                change.BrokenPermission);
        }

        foreach (var judged in broken)
        {
            var reported = new HashSet<PdfSignaturePermissionKind>();

            foreach (var change in judged.Changes)
            {
                if (change.BrokenPermission is { } permission && reported.Add(permission))
                {
                    reports.Add(
                        PdfDiagnosticSeverity.ConformanceLoss,
                        PdfDiagnosticCodes.WriteSignatureInvalidated,
                        $"The update broke {Describe(judged.Signature, change)}, as PdfSaveOptions.AllowInvalidatingSignatures allowed.");
                }
            }
        }

        return reports;
    }

    /// <summary>
    /// Gives the first change of <paramref name="judged"/> that breaks a permission — one there is, its verdict being
    /// <see cref="PdfChangeVerdict.ForbiddenChanges"/>.
    /// </summary>
    private static PdfObjectChange FirstBroken(PdfSignatureChanges judged) => judged.Changes.First(static change => change.BrokenPermission is not null);

    /// <summary>Describes the permission <paramref name="change"/> breaks, the signature that declares it, and the change.</summary>
    private static string Describe(PdfSignatureInfo signature, PdfObjectChange change)
    {
        var permission = change.BrokenPermission == PdfSignaturePermissionKind.FieldLock ? "field lock" : "DocMDP permission";
        var owner = signature.FieldName is { } name ? $"the signature field \"{name}\"" : signature.Id is { } id ? $"the signature dictionary {id}" : "a signature";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"the {permission} of {owner}: object {change.Id} {(change.Kind == PdfObjectChangeKind.Freed ? "freed" : change.Kind == PdfObjectChangeKind.Added ? "added" : "defined again")}, a change of class {change.Class}{(change.FieldName is { } field ? $" to the field \"{field}\"" : string.Empty)}");
    }

    /// <summary>
    /// Sets the edits of <paramref name="changes"/> against <paramref name="older"/>, a signed revision's view, as a diff whose
    /// newer side is <paramref name="document"/>.
    /// </summary>
    internal static PdfRevisionDiff Pending(PdfChangeSet changes, PdfDocument older, PdfDocument document)
    {
        var index = older.Reader.Index;
        var added = new List<PdfObjectId>();
        var changed = new List<PdfObjectId>();
        var unchanged = new List<PdfObjectId>();
        var freed = new List<PdfObjectId>();

        foreach (var change in changes.Changes())
        {
            var number = change.Id.Number;
            var had = index.TryGet(number, out var before) && before.Kind != XRefEntryKind.Free;
            var value = change.Kind == PdfChangeKind.Removed ? null : document.GetObject(change.Id);

            if (value is null or PdfNull)
            {
                if (had)
                {
                    freed.Add(new PdfObjectId(number, before.Generation));
                }

                continue;
            }

            if (!had)
            {
                added.Add(change.Id);
                continue;
            }

            var previous = older.GetObject(number);

            // A container is compared by what it holds: one put in an object's place frees it, an object put in its place is added.
            if (RevisionComparer.IsContainer(value))
            {
                if (!RevisionComparer.IsContainer(previous))
                {
                    freed.Add(new PdfObjectId(number, before.Generation));
                }

                continue;
            }

            if (RevisionComparer.IsContainer(previous))
            {
                added.Add(change.Id);
                continue;
            }

            (PdfObjectComparer.Compare(previous, value) == PdfObjectComparison.Different ? changed : unchanged).Add(change.Id);
        }

        // An /Info the change set took away, with no object of its own changed: the dictionary the signed revision named is
        // freed from the trailer, a change of the metadata.
        if (changes.InfoChanged && changes.Info is null && older.Trailer.GetRaw(PdfName.Info) is PdfReference info &&
            !changes.TryGet(info.Id.Number, out _) && index.TryGet(info.Id.Number, out var named) && named.Kind != XRefEntryKind.Free)
        {
            // In number order, as the change set's numbers come.
            var at = 0;

            while (at < freed.Count && freed[at].Number < info.Id.Number)
            {
                at++;
            }

            freed.Insert(at, new PdfObjectId(info.Id.Number, named.Generation));
        }

        return new PdfRevisionDiff(added.AsReadOnly(), changed.AsReadOnly(), unchanged.AsReadOnly(), freed.AsReadOnly());
    }
}
